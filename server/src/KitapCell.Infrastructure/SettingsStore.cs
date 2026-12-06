using System.Text.Json;
using KitapCell.Application;
using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Infrastructure;

/// <summary>Tipli ayar okuma/yazma. Kayıt yoksa varsayılan döner.</summary>
public sealed class SettingsStore(IAppDbContext db, TimeProvider clock)
{
    public const string ProfileKey = "library.profile";
    public const string NameKey = "library.name";
    public const string LoanPolicyKey = "circulation.policy";
    public const string AccentKey = "branding.accent";
    public const string LogoKey = "branding.logo";
    public const string ExternalNotificationsKey = "notifications.external";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<T> GetAsync<T>(string key, T fallback, CancellationToken ct = default)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null) return fallback;
        try { return JsonSerializer.Deserialize<T>(row.ValueJson, Json) ?? fallback; }
        catch (JsonException) { return fallback; }
    }

    public async Task SetAsync<T>(string key, T value, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(value, Json);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null)
            db.Settings.Add(new Setting { Key = key, ValueJson = json, UpdatedAt = clock.GetUtcNow() });
        else
        {
            row.ValueJson = json;
            row.UpdatedAt = clock.GetUtcNow();
        }
        await db.SaveChangesAsync(ct);
    }

    public Task<LoanPolicy> GetLoanPolicyAsync(CancellationToken ct = default) =>
        GetAsync(LoanPolicyKey, new LoanPolicy(), ct);
}
