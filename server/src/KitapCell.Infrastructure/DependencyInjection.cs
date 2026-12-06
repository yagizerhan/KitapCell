using KitapCell.Application;
using KitapCell.Application.Catalog;
using KitapCell.Application.Circulation;
using KitapCell.Application.Members;
using KitapCell.Infrastructure.Metadata;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KitapCell.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddKitapCellInfrastructure(this IServiceCollection services, DataDirectory dataDir)
    {
        services.AddSingleton(dataDir);
        services.AddSingleton(TimeProvider.System);
        // Cache=Shared kullanılmaz: paylaşılan önbellek bütün bağlantıları tek kilide bağlar ve eşzamanlı okumaları
        // sıraya sokar; WAL kipinde her bağlantının kendi önbelleğiyle okumalar paralel yürür.
        services.AddDbContext<KitapCellDbContext>(o => o
            .UseSqlite($"Data Source={dataDir.DatabasePath};Pooling=True;Default Timeout=30")
            .AddInterceptors(new SqlitePragmas()));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<KitapCellDbContext>());
        services.AddScoped<CirculationService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<MemberService>();
        services.AddScoped<KitapCell.Application.Reading.ShelfService>();
        services.AddScoped<KitapCell.Application.Reading.LibraryImportService>();
        services.AddScoped<KitapCell.Application.Social.NotificationService>();
        services.AddScoped<KitapCell.Application.Social.ActivityService>();
        services.AddMemoryCache();
        services.AddSingleton<IUserStampCache, UserStampCache>();
        services.AddSingleton<BrandingStore>();
        services.AddSingleton<FileStore>();
        services.AddSingleton<BackupService>();
        services.AddHostedService<AutoBackupService>();
        services.AddScoped<Ebooks.EbookImportService>();
        services.AddHostedService<Ebooks.EbookFolderWatcher>();
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddScoped<MetadataLookup>();

        var version = typeof(DependencyInjection).Assembly.GetName().Version?.ToString(3) ?? "1.1.0";
        void ConfigureClient(HttpClient c)
        {
            c.Timeout = TimeSpan.FromSeconds(8);
            c.DefaultRequestHeaders.UserAgent.ParseAdd($"KitapCell/{version} (+https://github.com/yagizerhan/KitapCell)");
        }
        services.AddHttpClient<OpenLibraryProvider>(ConfigureClient);
        services.AddHttpClient<GoogleBooksProvider>(ConfigureClient);
        services.AddHttpClient<ICoverStore, CoverStore>(ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHttpClient("webhook", c =>
            {
                c.Timeout = TimeSpan.FromSeconds(10);
                c.DefaultRequestHeaders.UserAgent.ParseAdd($"KitapCell/{version} (+https://github.com/yagizerhan/KitapCell)");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHttpClient(P2p.P2pSyncService.HttpClientName, c =>
            {
                c.Timeout = TimeSpan.FromSeconds(30);
                c.DefaultRequestHeaders.UserAgent.ParseAdd($"KitapCell/{version} (+https://github.com/yagizerhan/KitapCell)");
            });
        services.AddSingleton<P2p.P2pRelayHub>();
        services.AddSingleton<P2p.IRelayWebSocketConnector, P2p.DefaultRelayWebSocketConnector>();
        services.AddSingleton<P2p.P2pRelayManager>();
        services.AddHostedService(sp => sp.GetRequiredService<P2p.P2pRelayManager>());
        services.AddScoped<P2p.P2pSyncService>();
        services.AddHostedService<P2p.LanDiscoveryService>();
        services.AddHostedService<P2p.P2pBackgroundSyncService>();
        services.AddSingleton<ExternalNotificationDispatcher>();
        services.AddSingleton<KitapCell.Application.Social.IExternalNotificationDispatcher>(sp => sp.GetRequiredService<ExternalNotificationDispatcher>());
        services.AddScoped<IMetadataProvider>(sp => sp.GetRequiredService<OpenLibraryProvider>());
        services.AddScoped<IMetadataProvider>(sp => sp.GetRequiredService<GoogleBooksProvider>());
        services.AddScoped<SettingsStore>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        return services;
    }

    /// <summary>Migration'ları uygular ve SQLite'ı WAL kipine alır.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KitapCellDbContext>();
        // Sürüm yükseltmesinde şema değişecekse önce otomatik yedek al.
        var applied = (await db.Database.GetAppliedMigrationsAsync()).Any();
        var pending = (await db.Database.GetPendingMigrationsAsync()).Any();
        if (applied && pending)
            await scope.ServiceProvider.GetRequiredService<BackupService>().CreateAsync("pre-update");
        await db.Database.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        await DefaultCategories.EnsureAsync(db);
    }
}
