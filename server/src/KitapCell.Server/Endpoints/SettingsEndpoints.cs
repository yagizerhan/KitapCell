using KitapCell.Domain;
using KitapCell.Infrastructure;

namespace KitapCell.Server.Endpoints;

public sealed record LibrarySettings(string LibraryName, LibraryProfile Profile, GuestAccess GuestAccess, LoanPolicy LoanPolicy, bool SocialEnabled = true);

public static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/settings").WithTags("Ayarlar").RequireAuthorization(Permissions.SettingsWrite);

        g.MapGet("/", async (SettingsStore settings) => new LibrarySettings(
            await settings.GetAsync(SettingsStore.NameKey, "KitapCell"),
            await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution),
            await settings.GetAsync(CatalogEndpoints.GuestAccessKey, GuestAccess.None),
            await settings.GetLoanPolicyAsync(),
            await settings.GetAsync(SocialEndpoints.SocialEnabledKey, true)));

        g.MapPut("/", async (LibrarySettings body, SettingsStore settings) =>
        {
            var p = body.LoanPolicy;
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(body.LibraryName) || body.LibraryName.Length > 120) errors["libraryName"] = ["Kütüphane adı 1–120 karakter olmalı."];
            if (p.LoanDays is < 1 or > 365) errors["loanDays"] = ["Ödünç süresi 1–365 gün olmalı."];
            if (p.MaxActiveLoans is < 1 or > 100) errors["maxActiveLoans"] = ["Ödünç sınırı 1–100 olmalı."];
            if (p.FinePerDay is < 0 or > 1000) errors["finePerDay"] = ["Günlük ceza 0–1000 olmalı."];
            if (p.GraceDays is < 0 or > 60) errors["graceDays"] = ["Tolerans 0–60 gün olmalı."];
            if (p.MaxRenewals is < 0 or > 10) errors["maxRenewals"] = ["Yenileme sayısı 0–10 olmalı."];
            if (p.HoldDays is < 1 or > 30) errors["holdDays"] = ["Ayırtma bekleme süresi 1–30 gün olmalı."];
            if (p.MaxActiveHolds is < 0 or > 100) errors["maxActiveHolds"] = ["Ayırtma sınırı 0–100 olmalı."];
            if (p.FineBlockThreshold is < 0 or > 100000) errors["fineBlockThreshold"] = ["Ceza eşiği 0–100000 olmalı."];
            if (p.LostFee is < 0 or > 100000) errors["lostFee"] = ["Kayıp ücreti 0–100000 olmalı."];
            if (p.MinHoursForReputation is < 0 or > 720) errors["minHoursForReputation"] = ["Süre 0–720 saat olmalı."];
            p = p with
            {
                TimeZone = string.IsNullOrWhiteSpace(p.TimeZone) ? "Europe/Istanbul" : p.TimeZone.Trim(),
                ClosedWeekdays = (p.ClosedWeekdays ?? []).Where(d => d is >= 0 and <= 6).Distinct().Order().ToArray(),
                Holidays = (p.Holidays ?? []).Select(h => h.Trim())
                    .Where(h => DateOnly.TryParseExact(h, "yyyy-MM-dd", out _)).Distinct().Order().ToArray()
            };
            if ((p.ClosedWeekdays?.Length ?? 0) == 7) errors["closedWeekdays"] = ["Bütün günler kapalı olamaz."];
            if (p.MinReputation >= p.MaxReputation || p.BaseReputation < p.MinReputation || p.BaseReputation > p.MaxReputation)
                errors["baseReputation"] = ["İtibar sınırları tutarsız."];
            if (errors.Count > 0) return Results.ValidationProblem(errors, title: "Ayarları kontrol edin.");

            await settings.SetAsync(SettingsStore.NameKey, body.LibraryName.Trim());
            await settings.SetAsync(SettingsStore.ProfileKey, body.Profile);
            await settings.SetAsync(CatalogEndpoints.GuestAccessKey, body.GuestAccess);
            await settings.SetAsync(SettingsStore.LoanPolicyKey, p);
            await settings.SetAsync(SocialEndpoints.SocialEnabledKey, body.SocialEnabled);
            return Results.NoContent();
        })
            .Audited("settings.update", details: a => System.Text.Json.JsonSerializer.Serialize(a.OfType<LibrarySettings>().FirstOrDefault()));
    }
}
