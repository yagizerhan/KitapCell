using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace KitapCell.Infrastructure.P2p;

/// <summary>
/// Sıfır maliyetli STUN (RFC 5389) ile dış IP adresi keşfi. Router UPnP/port yönlendirme
/// açıksa doğrudan P2P adresini davet koduna eklemek için kullanılır; CGNAT arkasındaysa
/// bağlantı otomatik olarak E2EE WebSocket relay tüneline düşer.
/// </summary>
public static class NatTraversalService
{
    private static readonly (string Host, int Port)[] PublicStunServers =
    [
        ("stun.cloudflare.com", 3478),
        ("stun.l.google.com", 19302)
    ];

    public static async Task<string?> DiscoverExternalIpAsync(CancellationToken ct)
    {
        foreach (var (host, port) in PublicStunServers)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(2));
                var ip = await QueryStunAsync(host, port, cts.Token);
                if (ip is not null) return ip.ToString();
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException) { }
        }
        return null;
    }

    private static async Task<IPAddress?> QueryStunAsync(string host, int port, CancellationToken ct)
    {
        using var udp = new UdpClient();
        var req = new byte[20];
        BinaryPrimitives.WriteUInt16BigEndian(req.AsSpan(0, 2), 0x0001); // Binding Request
        BinaryPrimitives.WriteUInt16BigEndian(req.AsSpan(2, 2), 0);
        BinaryPrimitives.WriteUInt32BigEndian(req.AsSpan(4, 4), 0x2112A442); // Magic Cookie
        var txId = RandomNumberGenerator.GetBytes(12);
        Buffer.BlockCopy(txId, 0, req, 8, 12);

        await udp.SendAsync(req, host, port, ct);
        var res = await udp.ReceiveAsync(ct);
        var buf = res.Buffer;
        if (buf.Length < 20 || BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(0, 2)) != 0x0101)
            return null;

        var pos = 20;
        while (pos + 4 <= buf.Length)
        {
            var attrType = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(pos, 2));
            var attrLen = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(pos + 2, 2));
            pos += 4;
            if (pos + attrLen > buf.Length) break;

            // XOR-MAPPED-ADDRESS (0x0020)
            if (attrType == 0x0020 && attrLen >= 8 && buf[pos + 1] == 0x01)
            {
                var ipBytes = new byte[4];
                ipBytes[0] = (byte)(buf[pos + 4] ^ 0x21);
                ipBytes[1] = (byte)(buf[pos + 5] ^ 0x12);
                ipBytes[2] = (byte)(buf[pos + 6] ^ 0xA4);
                ipBytes[3] = (byte)(buf[pos + 7] ^ 0x42);
                return new IPAddress(ipBytes);
            }
            // MAPPED-ADDRESS (0x0001)
            if (attrType == 0x0001 && attrLen >= 8 && buf[pos + 1] == 0x01)
                return new IPAddress(buf.AsSpan(pos + 4, 4));

            pos += (attrLen + 3) & ~3;
        }
        return null;
    }
}
