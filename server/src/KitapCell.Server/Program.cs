using KitapCell.Server;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using KitapCell.Server.Endpoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting.WindowsServices;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Servis olarak çalışırken çalışma klasörü System32 olur; içerik kökünü exe'nin yanına sabitle.
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : default
});

builder.Host.UseWindowsService(o => o.ServiceName = "KitapCell");

// ── Veri klasörü ─────────────────────────────────────────────────────────────
var options = builder.Configuration.GetSection(KitapCellOptions.Section).Get<KitapCellOptions>() ?? new();
var dataDir = new DataDirectory(options.DataDir ?? DataDirectory.DefaultRoot(WindowsServiceHelpers.IsWindowsService()));
var dataLock = DataDirectoryLock.Acquire(dataDir);
// Bekleyen geri yükleme varsa veritabanı açılmadan önce yerine konur.
var restored = BackupService.ApplyPendingRestore(dataDir);

builder.Services.AddKitapCellInfrastructure(dataDir);
var urlsFromOutside = builder.ApplyServerConfig(dataDir);

// Oturum anahtarları veri klasöründe: yeniden başlatmada kimse oturumdan düşmez.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataDir.Keys))
    .SetApplicationName("KitapCell");

// ── Kimlik ve yetki ──────────────────────────────────────────────────────────
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "kitapcell";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.SlidingExpiration = true;
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        // API istemcisine yönlendirme değil, durum kodu dön.
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
        o.Events.OnValidatePrincipal = AuthClaims.ValidateAsync;
    });

var authz = builder.Services.AddAuthorizationBuilder();
foreach (var permission in Permissions.All)
    authz.AddPolicy(permission, p => p.RequireAuthenticatedUser().RequireClaim(AuthClaims.Permission, permission));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5) }));
    o.AddPolicy("kosync-auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(5) }));
    o.AddPolicy("kosync", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(5) }));
});

// ── Sıkıştırma ───────────────────────────────────────────────────────────────
// Arayüz paketleri (JS/CSS) ~4 kat küçülür; telefonda Wi-Fi üzerinden ilk açılış hızlanır. JSON yanıtları sıkıştırılmaz:
// küçükler (yerel ağda kazanç yok) ve HTTPS'te gizli bilgi taşıyan yanıtların sıkıştırılması (BREACH) önerilmez.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    o.MimeTypes = ["text/html", "text/css", "text/javascript", "application/javascript", "image/svg+xml",
        "application/manifest+json", "application/xml", "application/atom+xml", "text/csv", "text/markdown"];
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);

// ── API ──────────────────────────────────────────────────────────────────────
builder.Services.AddProblemDetails();
builder.Services.AddHostedService<HoldExpiryService>();
builder.Services.AddHostedService<NotificationScanService>();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase)));

var trustedIps = (options.TrustedProxies ?? [])
    .Select(s => IPAddress.TryParse(s.Trim(), out var ip) ? ip : null)
    .Where(ip => ip is not null).Select(ip => ip!).ToList();
var trustedNets = (options.TrustedNetworks ?? [])
    .Select(s => System.Net.IPNetwork.TryParse(s.Trim(), out var net) ? net : (System.Net.IPNetwork?)null)
    .Where(n => n is not null).Select(n => n!.Value).ToList();

if (options.BehindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        foreach (var ip in trustedIps) o.KnownProxies.Add(ip);
        foreach (var net in trustedNets) o.KnownIPNetworks.Add(net);
    });
}

var app = builder.Build();
app.Lifetime.ApplicationStopped.Register(dataLock.Dispose);

await app.Services.InitializeDatabaseAsync();
if (app.Environment.IsDevelopment() || args.Contains("--seed-sample"))
{
    using var scope = app.Services.CreateScope();
    await SampleData.SeedAsync(
        scope.ServiceProvider.GetRequiredService<KitapCellDbContext>(),
        scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>(),
        TimeProvider.System);
}

if (options.BehindProxy)
{
    if (trustedIps.Count == 0 && trustedNets.Count == 0)
        app.Logger.LogWarning("KitapCell:BehindProxy etkin ama TrustedProxies/TrustedNetworks tanımlanmadı; tüm vekil başlıklarına güveniliyor.");
    app.UseForwardedHeaders();
}

// İç hata ayrıntısı istemciye gitmez; Problem Details döner. Bozuk istek gövdesi 500 değil 400'dür.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError
});
app.UseStatusCodePages();
app.UseKitapCellSecurity();

app.UseResponseCompression();
// Vite çıktısındaki /assets dosyalarının adı içerik özetini taşır: bir yıl önbellekte kalabilir, hiç yeniden sorulmaz.
// index.html ve diğerleri her açılışta doğrulanır (304), böylece yeni sürüm hemen gelir.
var staticFiles = new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache"
};
app.UseDefaultFiles();
app.UseStaticFiles(staticFiles);
app.UseRateLimiter();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
app.UseAuthentication();
app.UseAuthorization();

// Geçici şifreyle giren kullanıcı şifresini değiştirmeden diğer API uçlarına erişemez.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api")
        && ctx.User.Identity?.IsAuthenticated == true
        && ctx.User.HasClaim(AuthClaims.MustChangePassword, "1"))
    {
        var p = ctx.Request.Path.Value ?? "";
        var allowed = p.Equals("/api/v1/auth/me", StringComparison.OrdinalIgnoreCase)
                      || p.Equals("/api/v1/auth/logout", StringComparison.OrdinalIgnoreCase)
                      || p.Equals("/api/v1/me/password", StringComparison.OrdinalIgnoreCase)
                      || p.Equals("/api/v1/setup/status", StringComparison.OrdinalIgnoreCase)
                      || p.Equals("/api/v1/branding", StringComparison.OrdinalIgnoreCase)
                      || p.Equals("/api/v1/branding/logo", StringComparison.OrdinalIgnoreCase);
        if (!allowed)
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new { title = "Devam etmek için önce şifrenizi değiştirmelisiniz.", status = 403 },
                options: null, contentType: "application/problem+json");
            return;
        }
    }
    await next();
});

if (app.Environment.IsDevelopment() || options.EnableOpenApi)
    app.MapOpenApi();
app.MapGet("/health", () => Results.Ok(new { status = "ok", version = typeof(Program).Assembly.GetName().Version?.ToString(3) }));

var api = app.MapGroup("/api/v1");
api.MapSetupEndpoints();
api.MapAuthEndpoints();
api.MapCatalogEndpoints();
api.MapCirculationEndpoints();
api.MapMemberEndpoints();
api.MapReadingEndpoints();
api.MapReportEndpoints();
api.MapCatalogAdminEndpoints();
api.MapSettingsEndpoints();
api.MapBackupEndpoints();
api.MapHoldEndpoints();
api.MapAuditEndpoints();
api.MapLibraryEndpoints();
api.MapFineEndpoints();
api.MapPersonalEndpoints();
api.MapSocialEndpoints();
api.MapNetworkEndpoints(urlsFromOutside);
api.MapP2pEndpoints(app);

app.MapOpdsEndpoints();
app.MapKosyncEndpoints();

// Bilinmeyen /api yolları 404; diğer her şey web arayüzüne (SPA) gider.
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html", staticFiles);

app.Logger.LogInformation("KitapCell veri klasörü: {DataDir}", dataDir.Root);
if (restored) app.Logger.LogWarning("Yedek geri yüklendi; önceki veriler backups/before-restore-* klasöründe.");
app.Run();

public partial class Program;
