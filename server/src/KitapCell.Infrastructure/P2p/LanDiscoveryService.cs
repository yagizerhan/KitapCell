using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure.P2p;

/// <summary>
/// Aynı Wi-Fi / okul ağındaki KitapCell düğümlerini merkezi sunucusuz UDP multicast üzerinden keşfeder.
/// Yalnızca TopicHash ve dinleme portunu yayınlar; alan sırrı veya kütüphane içeriği ağa açık gitmez.
/// </summary>
public sealed class LanDiscoveryService(
    IServiceScopeFactory scopes,
    IConfiguration config,
    ILogger<LanDiscoveryService> log) : BackgroundService
{
    public const string MulticastAddress = "239.255.75.67";
    public const int MulticastPort = 47567;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record BeaconPacket(string NodeId, int Port, string[] Topics);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (config.GetValue<bool>("KitapCell:DisableP2pBackground"))
            return;

        UdpClient? udp = null;
        try
        {
            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, MulticastPort));
            udp.JoinMulticastGroup(IPAddress.Parse(MulticastAddress));
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "LAN P2P keşif soketi açılamadı; keşif devre dışı bırakılıyor.");
            udp?.Dispose();
            return;
        }

        using (udp)
        {
            var listenTask = ListenLoopAsync(udp, stoppingToken);
            var announceTask = AnnounceLoopAsync(udp, stoppingToken);
            await Task.WhenAll(listenTask, announceTask);
        }
    }

    private async Task ListenLoopAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await udp.ReceiveAsync(ct);
                var packet = JsonSerializer.Deserialize<BeaconPacket>(result.Buffer, Json);
                if (packet is null || string.IsNullOrWhiteSpace(packet.NodeId) || packet.Port is < 1 or > 65535 || packet.Topics.Length == 0)
                    continue;

                var endpointUrl = $"http://{result.RemoteEndPoint.Address}:{packet.Port}";
                using var scope = scopes.CreateScope();
                var p2p = scope.ServiceProvider.GetRequiredService<P2pSyncService>();
                foreach (var topic in packet.Topics.Take(32))
                    await p2p.RegisterDiscoveredLanPeerAsync(topic, packet.NodeId, endpointUrl, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                log.LogDebug(ex, "LAN keşif paketi işlenemedi.");
            }
        }
    }

    private async Task AnnounceLoopAsync(UdpClient udp, CancellationToken ct)
    {
        var groupEp = new IPEndPoint(IPAddress.Parse(MulticastAddress), MulticastPort);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<KitapCellDbContext>();
                var p2p = scope.ServiceProvider.GetRequiredService<P2pSyncService>();
                var topics = await db.SharedSpaces.AsNoTracking()
                    .Where(s => s.IsActive)
                    .Select(s => s.TopicHash)
                    .ToArrayAsync(ct);

                if (topics.Length > 0)
                {
                    var port = ResolveListeningPort();
                    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new BeaconPacket(p2p.GetNodeId(), port, topics), Json));
                    await udp.SendAsync(bytes, groupEp, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                log.LogDebug(ex, "LAN keşif yayını başarısız.");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(25), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private int ResolveListeningPort()
    {
        var urls = config["urls"] ?? config["ASPNETCORE_URLS"];
        if (!string.IsNullOrWhiteSpace(urls))
        {
            var first = urls.Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (first is not null && Uri.TryCreate(first.Replace("+", "localhost").Replace("*", "localhost"), UriKind.Absolute, out var uri))
                return uri.Port;
        }
        return 5000;
    }
}
