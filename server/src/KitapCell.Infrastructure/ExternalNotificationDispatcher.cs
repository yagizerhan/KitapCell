using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KitapCell.Application.Social;
using KitapCell.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure;

public sealed class ExternalNotificationDispatcher(
    IDataProtectionProvider dataProtection,
    IServiceScopeFactory scopes,
    IHttpClientFactory httpFactory,
    ILogger<ExternalNotificationDispatcher> log) : IExternalNotificationDispatcher
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly IDataProtector _protector = dataProtection.CreateProtector("KitapCell.ExternalNotifications.v1");

    public string? Protect(string? plain) =>
        string.IsNullOrEmpty(plain) ? null : _protector.Protect(plain);

    public string? Unprotect(string? encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return null;
        try { return _protector.Unprotect(encrypted); }
        catch { return null; }
    }

    public static bool IsAllowedWebhookUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return false;
        var schemeOk = u.Scheme == Uri.UriSchemeHttps
                       || (u.Scheme == Uri.UriSchemeHttp && (u.IsLoopback || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)));
        if (!schemeOk) return false;
        if (u.Host.Equals("metadata.google.internal", StringComparison.OrdinalIgnoreCase)) return false;
        if (IPAddress.TryParse(u.Host, out var ip))
        {
            if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false;
            if (ip.IsIPv6LinkLocal) return false;
            var bytes = ip.GetAddressBytes();
            if (bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254) return false;
        }
        return true;
    }

    public async Task DispatchAsync(IReadOnlyList<ExternalDispatchItem> items, CancellationToken ct = default)
    {
        if (items.Count == 0) return;
        using var scope = scopes.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<SettingsStore>();
        var cfg = await settings.GetAsync(SettingsStore.ExternalNotificationsKey, new ExternalNotificationConfig(), ct);
        if (!cfg.SmtpEnabled && !cfg.WebhookEnabled) return;

        var enabledTypes = cfg.EnabledTypes.ToHashSet();
        var filtered = items.Where(i => enabledTypes.Contains(i.Type)).ToList();
        if (filtered.Count == 0) return;

        var libraryName = await settings.GetAsync(SettingsStore.NameKey, "KitapCell", ct);

        if (cfg.SmtpEnabled && !string.IsNullOrWhiteSpace(cfg.SmtpHost) && !string.IsNullOrWhiteSpace(cfg.SmtpFromEmail))
        {
            foreach (var item in filtered.Where(i => !string.IsNullOrWhiteSpace(i.UserEmail)))
            {
                try
                {
                    await SendEmailAsync(cfg, libraryName, item.UserEmail!, item.Type, item.Text, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning(ex, "Harici e-posta gönderilemedi ({User})", item.UserId);
                }
            }
        }

        if (cfg.WebhookEnabled && IsAllowedWebhookUrl(cfg.WebhookUrl))
        {
            foreach (var item in filtered)
            {
                try
                {
                    await SendWebhookAsync(cfg, libraryName, item, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning(ex, "Webhook bildirimi gönderilemedi ({Type})", item.Type);
                }
            }
        }
    }

    public async Task<string?> SendTestAsync(string channel, string? toEmail, CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<SettingsStore>();
        var cfg = await settings.GetAsync(SettingsStore.ExternalNotificationsKey, new ExternalNotificationConfig(), ct);
        var libraryName = await settings.GetAsync(SettingsStore.NameKey, "KitapCell", ct);

        if (channel == "smtp")
        {
            if (string.IsNullOrWhiteSpace(cfg.SmtpHost) || string.IsNullOrWhiteSpace(cfg.SmtpFromEmail))
                return "SMTP sunucusu ve gönderen e-posta ayarlanmalı.";
            if (string.IsNullOrWhiteSpace(toEmail) || !toEmail.Contains('@'))
                return "Test için geçerli bir alıcı e-posta adresi girin.";
            try
            {
                await SendEmailAsync(cfg, libraryName, toEmail.Trim(), NotificationType.DueSoon,
                    "Bu bir KitapCell deneme e-postasıdır. SMTP ayarlarınız çalışıyor.", ct);
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return $"E-posta gönderilemedi: {ex.Message}";
            }
        }

        if (channel == "webhook")
        {
            if (!IsAllowedWebhookUrl(cfg.WebhookUrl))
                return "Geçerli bir HTTPS webhook adresi girin.";
            try
            {
                await SendWebhookAsync(cfg, libraryName,
                    new ExternalDispatchItem(0, null, "Test", NotificationType.DueSoon,
                        "Bu bir KitapCell deneme webhook bildirimidir.", null), ct);
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return $"Webhook gönderilemedi: {ex.Message}";
            }
        }

        return "Bilinmeyen kanal.";
    }

    private async Task SendEmailAsync(ExternalNotificationConfig cfg, string libraryName, string toEmail,
        NotificationType type, string text, CancellationToken ct)
    {
        using var client = new SmtpClient(cfg.SmtpHost.Trim(), cfg.SmtpPort)
        {
            EnableSsl = cfg.SmtpUseSsl,
            Timeout = 10_000
        };
        if (!string.IsNullOrWhiteSpace(cfg.SmtpUser))
            client.Credentials = new NetworkCredential(cfg.SmtpUser.Trim(), Unprotect(cfg.SmtpPasswordEncrypted) ?? "");

        var fromName = string.IsNullOrWhiteSpace(cfg.SmtpFromName) ? libraryName : cfg.SmtpFromName.Trim();
        using var msg = new MailMessage(
            new MailAddress(cfg.SmtpFromEmail!.Trim(), fromName, Encoding.UTF8),
            new MailAddress(toEmail.Trim()))
        {
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            Subject = $"{libraryName}: {SubjectOf(type)}",
            Body = $"{text}\n\n— {libraryName}"
        };
        await client.SendMailAsync(msg, ct);
    }

    private async Task SendWebhookAsync(ExternalNotificationConfig cfg, string libraryName,
        ExternalDispatchItem item, CancellationToken ct)
    {
        var uri = new Uri(cfg.WebhookUrl!, UriKind.Absolute);
        object payload;
        if (uri.Host.EndsWith("discord.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith("discordapp.com", StringComparison.OrdinalIgnoreCase))
        {
            payload = new { content = $"**{libraryName}** · {item.UserName}: {item.Text}" };
        }
        else if (uri.Host.Equals("api.telegram.org", StringComparison.OrdinalIgnoreCase))
        {
            payload = new { text = $"{libraryName} · {item.UserName}: {item.Text}" };
        }
        else
        {
            payload = new
            {
                @event = item.Type.ToString(),
                text = item.Text,
                user = item.UserName,
                link = item.Link,
                timestamp = DateTimeOffset.UtcNow
            };
        }

        var json = JsonSerializer.Serialize(payload, JsonOpts);
        using var req = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (Unprotect(cfg.WebhookSecretEncrypted) is { Length: > 0 } secret)
        {
            var sig = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(json)));
            req.Headers.Add("X-KitapCell-Signature", $"sha256={sig}");
        }
        using var res = await httpFactory.CreateClient("webhook").SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
    }

    private static string SubjectOf(NotificationType t) => t switch
    {
        NotificationType.DueSoon => "İade tarihi yaklaştı",
        NotificationType.Overdue => "İade tarihi geçti",
        NotificationType.HoldReady => "Ayırttığınız kitap hazır",
        NotificationType.FineAdded => "Gecikme cezası",
        _ => "Bildirim"
    };
}
