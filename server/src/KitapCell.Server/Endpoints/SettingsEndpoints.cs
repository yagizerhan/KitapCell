using KitapCell.Domain;
using KitapCell.Infrastructure;

namespace KitapCell.Server.Endpoints;

public sealed record LibrarySettings(string LibraryName, LibraryProfile Profile, GuestAccess GuestAccess, LoanPolicy LoanPolicy, bool SocialEnabled = true, string Accent = "blue");

public sealed record BrandingInfo(string LibraryName, string Accent, bool HasLogo, string? LogoStamp);

public sealed record ExternalNotificationDto(
    bool SmtpEnabled, string SmtpHost, int SmtpPort, bool SmtpUseSsl, string? SmtpUser, bool HasSmtpPassword,
    string? SmtpFromEmail, string? SmtpFromName,
    bool WebhookEnabled, string? WebhookUrl, bool HasWebhookSecret,
    IReadOnlyList<NotificationType> EnabledTypes);

public sealed record ExternalNotificationInput(
    bool SmtpEnabled, string? SmtpHost, int SmtpPort, bool SmtpUseSsl, string? SmtpUser, string? SmtpPassword, bool ClearSmtpPassword,
    string? SmtpFromEmail, string? SmtpFromName,
    bool WebhookEnabled, string? WebhookUrl, string? WebhookSecret, bool ClearWebhookSecret,
    IReadOnlyList<NotificationType>? EnabledTypes);

public sealed record TestNotificationInput(string Channel, string? ToEmail);

public static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/branding", async (SettingsStore settings, BrandingStore branding) => new BrandingInfo(
            await settings.GetAsync(SettingsStore.NameKey, "KitapCell"),
            BrandingStore.NormalizeAccent(await settings.GetAsync(SettingsStore.AccentKey, "blue")),
            branding.HasLogo,
            branding.LogoStamp())).WithTags("Ayarlar");

        api.MapGet("/branding/logo", (BrandingStore branding, HttpResponse response) =>
        {
            response.Headers.CacheControl = "public, max-age=3600";
            var full = branding.ResolveLogo();
            if (full is null) return Results.NotFound();
            var info = new FileInfo(full);
            var type = info.Extension switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
            return Results.File(full, type, lastModified: info.LastWriteTimeUtc,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{info.LastWriteTimeUtc.Ticks:x}-{info.Length:x}\""));
        }).WithTags("Ayarlar");

        var g = api.MapGroup("/settings").WithTags("Ayarlar").RequireAuthorization(Permissions.SettingsWrite);

        g.MapGet("/", async (SettingsStore settings) => new LibrarySettings(
            await settings.GetAsync(SettingsStore.NameKey, "KitapCell"),
            await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution),
            await settings.GetAsync(CatalogEndpoints.GuestAccessKey, GuestAccess.None),
            await settings.GetLoanPolicyAsync(),
            await settings.GetAsync(SocialEndpoints.SocialEnabledKey, true),
            BrandingStore.NormalizeAccent(await settings.GetAsync(SettingsStore.AccentKey, "blue"))));

        g.MapPut("/", async (LibrarySettings body, SettingsStore settings) =>
        {
            var p = body.LoanPolicy;
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(body.LibraryName) || body.LibraryName.Length > 120) errors["libraryName"] = ["Kütüphane adı 1–120 karakter olmalı."];
            if (!BrandingStore.IsValidAccent(body.Accent)) errors["accent"] = ["Geçersiz vurgu rengi."];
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
            await settings.SetAsync(SettingsStore.AccentKey, body.Accent);
            return Results.NoContent();
        })
            .Audited("settings.update", details: a => System.Text.Json.JsonSerializer.Serialize(a.OfType<LibrarySettings>().FirstOrDefault()));

        g.MapPost("/logo", async (IFormFile file, BrandingStore branding, CancellationToken ct) =>
        {
            if (file.Length > BrandingStore.MaxLogoBytes)
                return Results.Problem(title: "Logo en fazla 2 MB olabilir.", statusCode: 413);
            try
            {
                await using var stream = file.OpenReadStream();
                await branding.SaveLogoAsync(stream, file.ContentType, ct);
                return Results.Ok(new { hasLogo = true, logoStamp = branding.LogoStamp() });
            }
            catch (InvalidDataException ex)
            {
                return Results.Problem(title: ex.Message, statusCode: 400);
            }
        }).DisableAntiforgery()
            .Audited("settings.logo.upload");

        g.MapDelete("/logo", (BrandingStore branding) =>
        {
            branding.DeleteLogo();
            return Results.NoContent();
        }).Audited("settings.logo.delete");

        g.MapGet("/notifications", async (SettingsStore settings) =>
        {
            var cfg = await settings.GetAsync(SettingsStore.ExternalNotificationsKey, new ExternalNotificationConfig());
            return new ExternalNotificationDto(
                cfg.SmtpEnabled, cfg.SmtpHost, cfg.SmtpPort, cfg.SmtpUseSsl, cfg.SmtpUser,
                !string.IsNullOrEmpty(cfg.SmtpPasswordEncrypted),
                cfg.SmtpFromEmail, cfg.SmtpFromName,
                cfg.WebhookEnabled, cfg.WebhookUrl,
                !string.IsNullOrEmpty(cfg.WebhookSecretEncrypted),
                cfg.EnabledTypes);
        });

        g.MapPut("/notifications", async (ExternalNotificationInput body, SettingsStore settings, ExternalNotificationDispatcher dispatcher) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (body.SmtpPort is < 1 or > 65535) errors["smtpPort"] = ["Port 1–65535 arasında olmalı."];
            var smtpHost = body.SmtpHost?.Trim() ?? "";
            var smtpFrom = string.IsNullOrWhiteSpace(body.SmtpFromEmail) ? null : body.SmtpFromEmail.Trim();
            if (body.SmtpEnabled)
            {
                if (string.IsNullOrWhiteSpace(smtpHost)) errors["smtpHost"] = ["SMTP sunucusu gerekli."];
                if (smtpFrom is null || !smtpFrom.Contains('@')) errors["smtpFromEmail"] = ["Geçerli bir gönderen e-posta adresi girin."];
            }
            var webhookUrl = string.IsNullOrWhiteSpace(body.WebhookUrl) ? null : body.WebhookUrl.Trim();
            if ((body.WebhookEnabled || webhookUrl is not null) && !ExternalNotificationDispatcher.IsAllowedWebhookUrl(webhookUrl))
                errors["webhookUrl"] = ["Webhook adresi geçerli bir HTTPS adresi olmalı."];
            if (errors.Count > 0) return Results.ValidationProblem(errors, title: "Bildirim ayarlarını kontrol edin.");

            var existing = await settings.GetAsync(SettingsStore.ExternalNotificationsKey, new ExternalNotificationConfig());
            var smtpPassEnc = body.ClearSmtpPassword ? null
                : !string.IsNullOrEmpty(body.SmtpPassword) ? dispatcher.Protect(body.SmtpPassword)
                : existing.SmtpPasswordEncrypted;
            var webhookSecEnc = body.ClearWebhookSecret ? null
                : !string.IsNullOrEmpty(body.WebhookSecret) ? dispatcher.Protect(body.WebhookSecret)
                : existing.WebhookSecretEncrypted;

            var next = new ExternalNotificationConfig
            {
                SmtpEnabled = body.SmtpEnabled,
                SmtpHost = smtpHost,
                SmtpPort = body.SmtpPort,
                SmtpUseSsl = body.SmtpUseSsl,
                SmtpUser = string.IsNullOrWhiteSpace(body.SmtpUser) ? null : body.SmtpUser.Trim(),
                SmtpPasswordEncrypted = smtpPassEnc,
                SmtpFromEmail = smtpFrom,
                SmtpFromName = string.IsNullOrWhiteSpace(body.SmtpFromName) ? null : body.SmtpFromName.Trim(),
                WebhookEnabled = body.WebhookEnabled,
                WebhookUrl = webhookUrl,
                WebhookSecretEncrypted = webhookSecEnc,
                EnabledTypes = (body.EnabledTypes ?? []).Where(Enum.IsDefined).Distinct().ToArray()
            };
            await settings.SetAsync(SettingsStore.ExternalNotificationsKey, next);
            return Results.NoContent();
        }).Audited("settings.notifications.update");

        g.MapPost("/notifications/test", async (TestNotificationInput body, ExternalNotificationDispatcher dispatcher, CancellationToken ct) =>
        {
            var err = await dispatcher.SendTestAsync(body.Channel, body.ToEmail, ct);
            return err is null ? Results.NoContent() : Results.Problem(title: err, statusCode: 400);
        });
    }
}
