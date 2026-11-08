using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace KitapCell.Server.Endpoints;

/// <summary>
/// Dinleme ayarı veri klasöründe <c>server.json</c> dosyasında durur (veritabanı açılmadan önce lazım).
/// Adres dışarıdan verilmişse (ASPNETCORE_URLS, --urls, Docker) bu dosya yok sayılır.
/// </summary>
public sealed record ServerConfig(bool ShareOnNetwork = false, int Port = 5000)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string PathIn(DataDirectory dir) => System.IO.Path.Combine(dir.Root, "server.json");

    public static ServerConfig Load(DataDirectory dir)
    {
        try { return JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(PathIn(dir)), Json) ?? new(); }
        catch (Exception ex) when (ex is IOException or JsonException) { return new(); }
    }

    public void Save(DataDirectory dir) => File.WriteAllText(PathIn(dir), JsonSerializer.Serialize(this, Json));

    public string Url => ShareOnNetwork ? $"http://0.0.0.0:{Port}" : $"http://127.0.0.1:{Port}";
}

public sealed record ServerInfo(string Version, string DataDirectory, IReadOnlyList<string> Listening, IReadOnlyList<string> LanUrls,
    bool ShareOnNetwork, int Port, bool ConfiguredExternally, string? PendingUrl);

public sealed record NetworkInput(bool ShareOnNetwork, int Port);

public static class NetworkEndpoints
{
    /// <summary>Program.cs'te: adres dışarıdan verilmemişse server.json'a göre dinle.</summary>
    public static bool ApplyServerConfig(this WebApplicationBuilder builder, DataDirectory dir)
    {
        var external = !string.IsNullOrEmpty(builder.Configuration["urls"]) || !string.IsNullOrEmpty(builder.Configuration["http_ports"]);
        if (!external) builder.WebHost.UseUrls(ServerConfig.Load(dir).Url);
        return external;
    }

    public static void MapNetworkEndpoints(this RouteGroupBuilder api, bool configuredExternally)
    {
        var g = api.MapGroup("/server").WithTags("Sunucu").RequireAuthorization(Permissions.ServerManage);

        g.MapGet("/info", (IServer server, DataDirectory dir) =>
        {
            var listening = server.Features.Get<IServerAddressesFeature>()?.Addresses.ToList() ?? [];
            var cfg = ServerConfig.Load(dir);
            var bound = listening.Select(a => new Uri(a.Replace("+", "0.0.0.0").Replace("*", "0.0.0.0").Replace("[::]", "0.0.0.0"))).ToList();
            var open = bound.Any(u => u.Host is "0.0.0.0");
            var lan = open ? LanAddresses().SelectMany(ip => bound.Select(u => $"http://{ip}:{u.Port}")).Distinct().ToList() : [];
            var current = bound.FirstOrDefault();
            var pending = configuredExternally || current is null || (cfg.ShareOnNetwork == open && cfg.Port == current.Port) ? null : cfg.Url;
            return new ServerInfo(typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?", dir.Root, listening, lan,
                cfg.ShareOnNetwork, cfg.Port, configuredExternally, pending);
        });

        g.MapPut("/network", (NetworkInput body, DataDirectory dir) =>
        {
            if (configuredExternally) return Results.Problem(title: "Dinleme adresi dışarıdan (ortam değişkeni/Docker) ayarlanmış.", statusCode: 409);
            if (body.Port is < 1024 or > 65535) return Results.Problem(title: "Port 1024–65535 arasında olmalı.", statusCode: 400);
            new ServerConfig(body.ShareOnNetwork, body.Port).Save(dir);
            return Results.NoContent();
        }).Audited("server.network", details: a => a.OfType<NetworkInput>().FirstOrDefault()?.ToString());
    }

    /// <summary>Bu bilgisayarın yerel ağ IPv4 adresleri (sanal/döngü bağdaştırıcıları hariç).</summary>
    public static IEnumerable<string> LanAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                        && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                        && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                        && !n.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase))
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !a.ToString().StartsWith("169.254."))
            .Select(a => a.ToString())
            .Distinct();
}
