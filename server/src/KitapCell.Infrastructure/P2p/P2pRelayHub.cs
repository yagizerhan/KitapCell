using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace KitapCell.Infrastructure.P2p;

/// <summary>
/// Kör (end-to-end şifreli) WebSocket relay çerçevesi. Relay sunucusu yalnızca topicHash ve
/// hedef nodeId'yi görür; PayloadBase64 alanı AES-256-GCM ile şifrelidir ve okunamaz.
/// </summary>
public sealed record RelayFrame(
    string Kind,
    string RequestId,
    string FromNodeId,
    string? ToNodeId,
    string PayloadBase64);

/// <summary>
/// CGNAT arkasındaki iki KitapCell düğümünün port açmadan giden (outbound) WebSocket bağlantısıyla
/// buluşmasını sağlayan kör bellek içi relay merkezi. Veri saklamaz, şifre çözmez.
/// </summary>
public sealed class P2pRelayHub
{
    public const int MaxMessageBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class PeerSocket(string nodeId, WebSocket socket)
    {
        public string NodeId { get; } = nodeId;
        public WebSocket Socket { get; } = socket;
        public SemaphoreSlim SendLock { get; } = new(1, 1);
    }

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, PeerSocket>> _rooms = new(StringComparer.OrdinalIgnoreCase);

    public async Task HandleWebSocketAsync(string topicHash, string nodeId, WebSocket ws, CancellationToken ct)
    {
        var room = _rooms.GetOrAdd(topicHash, _ => new ConcurrentDictionary<string, PeerSocket>(StringComparer.Ordinal));
        var peer = new PeerSocket(nodeId, ws);
        room[nodeId] = peer;

        try
        {
            var buffer = new byte[64 * 1024];
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await ws.ReceiveAsync(buffer, ct);
                    if (result.MessageType == WebSocketMessageType.Close)
                        return;
                    if (ms.Length + result.Count > MaxMessageBytes)
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Frame too large", ct);
                        return;
                    }
                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                if (result.MessageType != WebSocketMessageType.Text || ms.Length == 0)
                    continue;

                var raw = ms.ToArray();
                RelayFrame? frame;
                try { frame = JsonSerializer.Deserialize<RelayFrame>(raw, Json); }
                catch (JsonException) { continue; }
                if (frame is null) continue;

                // Hedef nodeId belirtilmişse yalnızca ona, yoksa odadaki diğer tüm eşlere ilet.
                if (!string.IsNullOrWhiteSpace(frame.ToNodeId))
                {
                    if (room.TryGetValue(frame.ToNodeId, out var target) && target.Socket.State == WebSocketState.Open)
                        await SendSafeAsync(target, raw, ct);
                }
                else
                {
                    foreach (var kv in room)
                    {
                        if (string.Equals(kv.Key, nodeId, StringComparison.Ordinal)) continue;
                        if (kv.Value.Socket.State != WebSocketState.Open) continue;
                        await SendSafeAsync(kv.Value, raw, ct);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (WebSocketException) { }
        finally
        {
            room.TryRemove(nodeId, out _);
            if (room.IsEmpty) _rooms.TryRemove(topicHash, out _);
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); }
                catch { /* en iyi çaba */ }
            }
        }
    }

    private static async Task SendSafeAsync(PeerSocket target, byte[] bytes, CancellationToken ct)
    {
        await target.SendLock.WaitAsync(ct);
        try
        {
            if (target.Socket.State == WebSocketState.Open)
                await target.Socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
        catch (WebSocketException) { }
        finally
        {
            target.SendLock.Release();
        }
    }
}
