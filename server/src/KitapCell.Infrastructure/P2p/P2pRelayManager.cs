using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure.P2p;

public sealed record RelayRpcRequest(
    string Action,
    string GrantToken,
    P2pSyncRequest? Sync = null,
    string? Sha256 = null,
    int ChunkIndex = 0);

public sealed record RelayRpcResponse(
    int StatusCode,
    P2pSyncResponse? Sync = null,
    string? BinaryBase64 = null,
    int ChunkIndex = 0,
    int TotalChunks = 1,
    string? Error = null);

public interface IRelayWebSocketConnector
{
    Task<WebSocket> ConnectAsync(Uri uri, CancellationToken ct);
}

public sealed class DefaultRelayWebSocketConnector : IRelayWebSocketConnector
{
    public async Task<WebSocket> ConnectAsync(Uri uri, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(25);
        await ws.ConnectAsync(uri, ct);
        return ws;
    }
}

/// <summary>
/// CGNAT arkasındaki düğümler için giden (outbound) WebSocket relay bağlantılarını yönetir.
/// Tüm mesajlar SpaceSecret ile AES-256-GCM uçtan uca şifrelenir; relay sunucusu içeriği göremez.
/// </summary>
public sealed class P2pRelayManager : IHostedService, IDisposable
{
    public const int BlobChunkBytes = 512 * 1024; // 512 KB parça -> base64 ~683 KB, her relay çerçevesine rahat sığar.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private sealed class SpaceContext(string topicHash, string spaceKey, string spaceSecret)
    {
        public string TopicHash { get; } = topicHash;
        public string SpaceKey { get; } = spaceKey;
        public string SpaceSecret { get; } = spaceSecret;
    }

    private sealed class RelayConnection(string key, string topicHash, string relayUrl, WebSocket socket, CancellationTokenSource cts)
    {
        public string Key { get; } = key;
        public string TopicHash { get; } = topicHash;
        public string RelayUrl { get; } = relayUrl;
        public WebSocket Socket { get; } = socket;
        public CancellationTokenSource Cts { get; } = cts;
        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }

    private readonly IServiceScopeFactory _scopes;
    private readonly IRelayWebSocketConnector _connector;
    private readonly IDataProtector _protector;
    private readonly DataDirectory _dataDir;
    private readonly TimeProvider _clock;
    private readonly IConfiguration _config;
    private readonly ILogger<P2pRelayManager> _log;

    private readonly ConcurrentDictionary<string, SpaceContext> _spaces = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, RelayConnection> _connections = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<RelayRpcResponse>> _pending = new(StringComparer.Ordinal);
    private CancellationTokenSource? _hostCts;

    public P2pRelayManager(
        IServiceScopeFactory scopes,
        IRelayWebSocketConnector connector,
        IDataProtectionProvider dp,
        DataDirectory dataDir,
        TimeProvider clock,
        IConfiguration config,
        ILogger<P2pRelayManager> log)
    {
        _scopes = scopes;
        _connector = connector;
        _protector = dp.CreateProtector("KitapCell.P2p.Secrets.v1");
        _dataDir = dataDir;
        _clock = clock;
        _config = config;
        _log = log;
    }

    private string GetNodeId()
    {
        var path = Path.Combine(_dataDir.Keys, "p2p-node-id.txt");
        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path).Trim();
            if (!string.IsNullOrWhiteSpace(existing)) return existing;
        }
        var fresh = $"kc-node-{Guid.NewGuid():N}";
        Directory.CreateDirectory(_dataDir.Keys);
        File.WriteAllText(path, fresh);
        return fresh;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _hostCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (!_config.GetValue<bool>("KitapCell:DisableP2pBackground"))
            _ = Task.Run(() => MaintainConnectionsLoopAsync(_hostCts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_hostCts is not null) await _hostCts.CancelAsync();
        foreach (var conn in _connections.Values)
        {
            try { await conn.Cts.CancelAsync(); } catch { }
            try { conn.Socket.Dispose(); } catch { }
        }
        _connections.Clear();
    }

    public int GetConnectedRelayCount(string topicHash) =>
        _connections.Values.Count(c =>
            string.Equals(c.TopicHash, topicHash, StringComparison.OrdinalIgnoreCase)
            && c.Socket.State == WebSocketState.Open);

    public async Task EnsureConnectedAsync(
        string topicHash,
        string spaceKey,
        string spaceSecret,
        IReadOnlyList<string> relayUrls,
        CancellationToken ct)
    {
        _spaces[topicHash] = new SpaceContext(topicHash, spaceKey, spaceSecret);
        var nodeId = GetNodeId();

        foreach (var raw in relayUrls)
        {
            var wsUri = BuildRelayWebSocketUri(raw, topicHash, nodeId);
            if (wsUri is null) continue;
            var key = $"{topicHash}|{raw.Trim().TrimEnd('/')}";
            if (_connections.TryGetValue(key, out var existing) && existing.Socket.State == WebSocketState.Open)
                continue;

            try
            {
                var ws = await _connector.ConnectAsync(wsUri, ct);
                var cts = _hostCts is not null
                    ? CancellationTokenSource.CreateLinkedTokenSource(_hostCts.Token)
                    : new CancellationTokenSource();
                var conn = new RelayConnection(key, topicHash, raw, ws, cts);
                _connections[key] = conn;
                _ = Task.Run(() => ReceiveLoopAsync(conn), CancellationToken.None);
            }
            catch (Exception ex) when (ex is WebSocketException or HttpRequestException or OperationCanceledException or InvalidOperationException)
            {
                _log.LogDebug(ex, "P2P relay bağlantısı kurulamadı: {Relay}", raw);
            }
        }
    }

    public async Task<RelayRpcResponse?> SendRpcAsync(
        string topicHash,
        string spaceSecret,
        RelayRpcRequest request,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var active = _connections.Values
            .Where(c => string.Equals(c.TopicHash, topicHash, StringComparison.OrdinalIgnoreCase) && c.Socket.State == WebSocketState.Open)
            .ToList();
        if (active.Count == 0) return null;

        var reqId = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<RelayRpcResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[reqId] = tcs;

        try
        {
            var plain = JsonSerializer.SerializeToUtf8Bytes(request, Json);
            var cipher = P2pCrypto.EncryptAesGcm(spaceSecret, plain);
            var frame = new RelayFrame("req", reqId, GetNodeId(), null, Convert.ToBase64String(cipher));
            var frameBytes = JsonSerializer.SerializeToUtf8Bytes(frame, Json);

            foreach (var conn in active)
                await SendFrameAsync(conn, frameBytes, ct);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled());

            return await tcs.Task;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            _pending.TryRemove(reqId, out _);
        }
    }

    private async Task ReceiveLoopAsync(RelayConnection conn)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (conn.Socket.State == WebSocketState.Open && !conn.Cts.IsCancellationRequested)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await conn.Socket.ReceiveAsync(buffer, conn.Cts.Token);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    if (ms.Length + result.Count > P2pRelayHub.MaxMessageBytes) return;
                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                if (result.MessageType != WebSocketMessageType.Text || ms.Length == 0) continue;

                RelayFrame? frame;
                try { frame = JsonSerializer.Deserialize<RelayFrame>(ms.ToArray(), Json); }
                catch (JsonException) { continue; }
                if (frame is null || !_spaces.TryGetValue(conn.TopicHash, out var spaceCtx)) continue;

                byte[]? plain;
                try { plain = P2pCrypto.DecryptAesGcm(spaceCtx.SpaceSecret, Convert.FromBase64String(frame.PayloadBase64)); }
                catch (FormatException) { continue; }
                if (plain is null) continue;

                if (frame.Kind == "res")
                {
                    var res = JsonSerializer.Deserialize<RelayRpcResponse>(plain, Json);
                    if (res is not null && _pending.TryGetValue(frame.RequestId, out var waiter))
                        waiter.TrySetResult(res);
                }
                else if (frame.Kind == "req")
                {
                    var req = JsonSerializer.Deserialize<RelayRpcRequest>(plain, Json);
                    if (req is not null)
                        _ = Task.Run(() => HandleIncomingRpcAsync(conn, spaceCtx, frame, req), CancellationToken.None);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            _connections.TryRemove(conn.Key, out _);
            try { conn.Socket.Dispose(); } catch { }
        }
    }

    private async Task HandleIncomingRpcAsync(RelayConnection conn, SpaceContext spaceCtx, RelayFrame frame, RelayRpcRequest req)
    {
        try
        {
            var grant = P2pCrypto.VerifyGrantToken(req.GrantToken, spaceCtx.SpaceKey, _clock.GetUtcNow());
            RelayRpcResponse response;
            if (grant is null)
            {
                response = new RelayRpcResponse(401, Error: "Geçersiz veya süresi dolmuş yetki belgesi.");
            }
            else
            {
                using var scope = _scopes.CreateScope();
                var p2p = scope.ServiceProvider.GetRequiredService<P2pSyncService>();
                var db = scope.ServiceProvider.GetRequiredService<KitapCellDbContext>();
                var space = await db.SharedSpaces.FirstOrDefaultAsync(s => s.TopicHash == spaceCtx.TopicHash && s.IsActive, conn.Cts.Token);
                if (space is null)
                {
                    response = new RelayRpcResponse(404, Error: "Ortak kütüphane bulunamadı.");
                }
                else if (req.Action == "sync" && req.Sync is not null)
                {
                    if (!grant.Permissions.HasFlag(P2pPermissions.ViewCatalog))
                        response = new RelayRpcResponse(403, Error: "Katalog görme yetkisi yok.");
                    else
                    {
                        var syncRes = await p2p.HandleIncomingSyncAsync(space, grant, req.Sync, conn.Cts.Token);
                        response = new RelayRpcResponse(200, Sync: syncRes);
                    }
                }
                else if (req.Action == "cover" && !string.IsNullOrWhiteSpace(req.Sha256))
                {
                    if (!grant.Permissions.HasFlag(P2pPermissions.ViewCatalog))
                        response = new RelayRpcResponse(403, Error: "Katalog görme yetkisi yok.");
                    else
                    {
                        var coverPath = await p2p.ResolveSharedCoverPathAsync(space.Id, req.Sha256, conn.Cts.Token);
                        if (coverPath is null)
                            response = new RelayRpcResponse(404, Error: "Kapak bulunamadı.");
                        else
                        {
                            var bytes = await File.ReadAllBytesAsync(coverPath, conn.Cts.Token);
                            response = new RelayRpcResponse(200, BinaryBase64: Convert.ToBase64String(bytes));
                        }
                    }
                }
                else if (req.Action == "blob" && !string.IsNullOrWhiteSpace(req.Sha256))
                {
                    if (!grant.Permissions.HasFlag(P2pPermissions.DownloadFiles))
                        response = new RelayRpcResponse(403, Error: "Dosya indirme yetkisi yok.");
                    else
                    {
                        var blobPath = await p2p.ResolveSharedBlobPathAsync(space.Id, req.Sha256, conn.Cts.Token);
                        if (blobPath is null)
                            response = new RelayRpcResponse(404, Error: "Dosya bulunamadı.");
                        else
                        {
                            var info = new FileInfo(blobPath);
                            var totalChunks = Math.Max(1, (int)Math.Ceiling(info.Length / (double)BlobChunkBytes));
                            var idx = Math.Clamp(req.ChunkIndex, 0, totalChunks - 1);
                            var offset = (long)idx * BlobChunkBytes;
                            var len = (int)Math.Min(BlobChunkBytes, Math.Max(0, info.Length - offset));
                            var buf = new byte[len];
                            await using (var fs = File.OpenRead(blobPath))
                            {
                                fs.Seek(offset, SeekOrigin.Begin);
                                await fs.ReadExactlyAsync(buf, conn.Cts.Token);
                            }
                            response = new RelayRpcResponse(200, BinaryBase64: Convert.ToBase64String(buf), ChunkIndex: idx, TotalChunks: totalChunks);
                        }
                    }
                }
                else
                {
                    response = new RelayRpcResponse(400, Error: "Desteklenmeyen işlem.");
                }
            }

            var plain = JsonSerializer.SerializeToUtf8Bytes(response, Json);
            var cipher = P2pCrypto.EncryptAesGcm(spaceCtx.SpaceSecret, plain);
            var outFrame = new RelayFrame("res", frame.RequestId, GetNodeId(), frame.FromNodeId, Convert.ToBase64String(cipher));
            await SendFrameAsync(conn, JsonSerializer.SerializeToUtf8Bytes(outFrame, Json), conn.Cts.Token);
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Relay RPC isteği işlenemedi.");
        }
    }

    private async Task MaintainConnectionsLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<KitapCellDbContext>();
                var spaces = await db.SharedSpaces.AsNoTracking()
                    .Where(s => s.IsActive && s.RelayUrlsJson != null)
                    .ToListAsync(ct);

                foreach (var s in spaces)
                {
                    var relays = ParseRelayUrls(s.RelayUrlsJson);
                    if (relays.Count == 0) continue;
                    var secret = _protector.Unprotect(s.SecretKeyProtected);
                    await EnsureConnectedAsync(s.TopicHash, s.SpaceKey, secret, relays, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _log.LogDebug(ex, "Relay bakım döngüsü hatası."); }

            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private static async Task SendFrameAsync(RelayConnection conn, byte[] bytes, CancellationToken ct)
    {
        await conn.SendLock.WaitAsync(ct);
        try
        {
            if (conn.Socket.State == WebSocketState.Open)
                await conn.Socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
        finally
        {
            conn.SendLock.Release();
        }
    }

    public static Uri? BuildRelayWebSocketUri(string rawRelayUrl, string topicHash, string nodeId)
    {
        var trimmed = rawRelayUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return null;
        var scheme = uri.Scheme.ToLowerInvariant() switch
        {
            "http" => "ws",
            "https" => "wss",
            "ws" => "ws",
            "wss" => "wss",
            _ => null
        };
        if (scheme is null) return null;
        var basePath = uri.AbsolutePath.TrimEnd('/');
        var path = basePath.Contains("/relay/", StringComparison.OrdinalIgnoreCase)
            ? basePath
            : $"{basePath}/p2p/v1/relay/{Uri.EscapeDataString(topicHash)}";
        var builder = new UriBuilder(uri)
        {
            Scheme = scheme,
            Path = path,
            Query = $"nodeId={Uri.EscapeDataString(nodeId)}"
        };
        return builder.Uri;
    }

    public static List<string> ParseRelayUrls(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json, Json)?.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? []; }
        catch (JsonException) { return []; }
    }

    public static string? SerializeRelayUrls(IEnumerable<string>? urls)
    {
        if (urls is null) return null;
        var clean = urls
            .Select(u => u.Trim().TrimEnd('/'))
            .Where(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "ws" or "wss")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return clean.Count == 0 ? null : JsonSerializer.Serialize(clean, Json);
    }

    public void Dispose()
    {
        _hostCts?.Dispose();
    }
}
