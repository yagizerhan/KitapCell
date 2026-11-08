using KitapCell.Application;
using KitapCell.Application.Circulation;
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
        services.AddDbContext<KitapCellDbContext>(o =>
            o.UseSqlite($"Data Source={dataDir.DatabasePath};Cache=Shared;Pooling=True"));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<KitapCellDbContext>());
        services.AddScoped<CirculationService>();
        services.AddScoped<SettingsStore>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        return services;
    }

    /// <summary>Migration'ları uygular ve SQLite'ı WAL kipine alır.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KitapCellDbContext>();
        await db.Database.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
    }
}
