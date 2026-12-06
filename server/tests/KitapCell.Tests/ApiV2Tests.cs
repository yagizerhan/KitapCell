using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using SkiaSharp;

namespace KitapCell.Tests;

[Collection("Api")]
public sealed class ApiV2Tests : IClassFixture<ApiTests.App>
{
    private const string AdminEmail = "yonetici@kitapcell.test";
    private const string AdminPassword = "Test-Sifre-12345";
    private readonly ApiTests.App _app;

    public ApiV2Tests(ApiTests.App app) => _app = app;

    private HttpClient Client()
    {
        var c = _app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = true });
        c.DefaultRequestHeaders.Add("X-KitapCell", "1");
        return c;
    }

    private async Task<HttpClient> AdminAsync()
    {
        var c = Client();
        var status = await c.GetFromJsonAsync<SetupStatusDto>("/api/v1/setup/status");
        if (status is { IsConfigured: false })
        {
            var setup = await c.PostAsJsonAsync("/api/v1/setup", new
            {
                profile = "institution", libraryName = "Test Kütüphanesi", adminName = "Test Yönetici",
                adminEmail = AdminEmail, adminPassword = AdminPassword
            });
            Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());
        }
        var login = await c.PostAsJsonAsync("/api/v1/auth/login", new { login = AdminEmail, password = AdminPassword });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        return c;
    }

    private sealed record SetupStatusDto(bool IsConfigured);
    private sealed record CreatedMemberDto(int Id, int BorrowerId, string TemporaryPassword);
    private sealed record CategoryRow(int Id, string Name);
    private sealed record CreatedWorkDto(int WorkId, int EditionId);
    private sealed record PagedWorks(List<WorkItemDto> Items, int Total);
    private sealed record WorkItemDto(int Id, string Title);
    private sealed record BrandingDto(string LibraryName, string Accent, bool HasLogo, string? LogoStamp);
    private sealed record SettingsDto(string LibraryName, string Profile, string GuestAccess, object LoanPolicy, bool SocialEnabled, string Accent);
    private sealed record ExternalNotifDto(bool SmtpEnabled, string SmtpHost, int SmtpPort, bool SmtpUseSsl, string? SmtpUser,
        bool HasSmtpPassword, string? SmtpFromEmail, string? SmtpFromName, bool WebhookEnabled, string? WebhookUrl, bool HasWebhookSecret, List<string> EnabledTypes);

    [Fact]
    public async Task Turkish_I_email_login_and_max_password_length_are_enforced()
    {
        var admin = await AdminAsync();
        var email = $"info.{Guid.NewGuid():N}@kitapcell.test";
        var created = await admin.PostAsJsonAsync("/api/v1/members", new { displayName = "Bilgi Üye", email, role = "member" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var temp = (await created.Content.ReadFromJsonAsync<CreatedMemberDto>())!.TemporaryPassword;

        var member = Client();
        var prev = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            // Büyük I ile giriş (Türkçe kültürde ToLower() 'ı' üretse de ToLowerInvariant() 'i' üretmeli).
            var login = await member.PostAsJsonAsync("/api/v1/auth/login", new { login = email.ToUpperInvariant(), password = temp });
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        }
        finally
        {
            CultureInfo.CurrentCulture = prev;
        }

        // 128 karakterden uzun şifre reddedilir.
        var tooLong = new string('a', 129);
        Assert.Equal(HttpStatusCode.BadRequest, (await member.PutAsJsonAsync("/api/v1/me/password",
            new { currentPassword = temp, newPassword = tooLong })).StatusCode);

        var anon = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/auth/login",
            new { login = email, password = tooLong })).StatusCode);
    }

    [Fact]
    public async Task Fts5_searches_title_author_description_keywords_and_stays_in_sync()
    {
        var admin = await AdminAsync();
        var cats = await admin.GetFromJsonAsync<List<CategoryRow>>("/api/v1/categories");
        var catId = cats![0].Id;

        var createdRes = await admin.PostAsJsonAsync("/api/v1/works", new
        {
            title = "Kürk Mantolu Madonna", authors = new[] { "Sabahattin Ali" }, categoryId = catId,
            description = "Soğuk bir kış günü ve gizli bir not defteri.", language = "tr",
            copies = 1, source = "manual"
        });
        Assert.Equal(HttpStatusCode.Created, createdRes.StatusCode);
        var created = (await createdRes.Content.ReadFromJsonAsync<CreatedWorkDto>())!;

        var byTitle = await admin.GetFromJsonAsync<PagedWorks>("/api/v1/works?q=kurk");
        Assert.Contains(byTitle!.Items, w => w.Id == created.WorkId);

        var byDesc = await admin.GetFromJsonAsync<PagedWorks>("/api/v1/works?q=defteri");
        Assert.Contains(byDesc!.Items, w => w.Id == created.WorkId);

        // FTS5 rezerve anahtar sözcüğü ("not") sözdizimi hatası vermeden aranabilmeli.
        var byKeyword = await admin.GetFromJsonAsync<PagedWorks>("/api/v1/works?q=not");
        Assert.Contains(byKeyword!.Items, w => w.Id == created.WorkId);

        // Güncelleme sonrası eski terim düşer, yeni terim bulunur.
        var update = await admin.PutAsJsonAsync($"/api/v1/works/{created.WorkId}", new
        {
            title = "Değişmiş Başlık", subtitle = (string?)null, authors = new[] { "Sabahattin Ali" },
            categoryId = catId, description = "Tamamen farklı özet", language = "tr",
            firstPublishedYear = (int?)null, editionId = created.EditionId, isbn = (string?)null,
            publisher = (string?)null, publishedYear = (int?)null, pageCount = (int?)null
        });
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        Assert.DoesNotContain((await admin.GetFromJsonAsync<PagedWorks>("/api/v1/works?q=kurk"))!.Items, w => w.Id == created.WorkId);
        Assert.Contains((await admin.GetFromJsonAsync<PagedWorks>("/api/v1/works?q=degismis"))!.Items, w => w.Id == created.WorkId);

        // Silme sonrası FTS5'ten de çıkar.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/works/{created.WorkId}")).StatusCode);
        Assert.DoesNotContain((await admin.GetFromJsonAsync<PagedWorks>("/api/v1/works?q=degismis"))!.Items, w => w.Id == created.WorkId);
    }

    [Fact]
    public async Task Branding_accent_and_logo_lifecycle()
    {
        var admin = await AdminAsync();
        var initial = await Client().GetFromJsonAsync<BrandingDto>("/api/v1/branding");
        Assert.Equal("blue", initial!.Accent);

        var currentSettings = await admin.GetFromJsonAsync<SettingsDto>("/api/v1/settings");
        Assert.NotNull(currentSettings);

        var badAccent = await admin.PutAsJsonAsync("/api/v1/settings", new
        {
            currentSettings.LibraryName, currentSettings.Profile, currentSettings.GuestAccess,
            currentSettings.LoanPolicy, currentSettings.SocialEnabled, accent = "neon-invalid"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badAccent.StatusCode);

        var okAccent = await admin.PutAsJsonAsync("/api/v1/settings", new
        {
            currentSettings.LibraryName, currentSettings.Profile, currentSettings.GuestAccess,
            currentSettings.LoanPolicy, currentSettings.SocialEnabled, accent = "emerald"
        });
        Assert.Equal(HttpStatusCode.NoContent, okAccent.StatusCode);
        Assert.Equal("emerald", (await Client().GetFromJsonAsync<BrandingDto>("/api/v1/branding"))!.Accent);

        byte[] png;
        using (var bmp = new SKBitmap(128, 128))
        {
            bmp.Erase(SKColors.Teal);
            using var img = SKImage.FromBitmap(bmp);
            png = img.Encode(SKEncodedImageFormat.Png, 90).ToArray();
        }
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(png);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        form.Add(fileContent, "file", "logo.png");

        var upload = await admin.PostAsync("/api/v1/settings/logo", form);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);

        var logoGet = await Client().GetAsync("/api/v1/branding/logo");
        Assert.Equal(HttpStatusCode.OK, logoGet.StatusCode);
        Assert.Equal("image/png", logoGet.Content.Headers.ContentType!.MediaType);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/settings/logo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client().GetAsync("/api/v1/branding/logo")).StatusCode);
    }

    [Fact]
    public async Task External_notification_settings_protect_secrets_and_reject_metadata_urls()
    {
        var admin = await AdminAsync();

        var bad = await admin.PutAsJsonAsync("/api/v1/settings/notifications", new
        {
            smtpEnabled = false, smtpHost = "", smtpPort = 587, smtpUseSsl = true,
            smtpUser = (string?)null, smtpPassword = (string?)null, clearSmtpPassword = false,
            smtpFromEmail = (string?)null, smtpFromName = (string?)null,
            webhookEnabled = true, webhookUrl = "http://169.254.169.254/latest/meta-data",
            webhookSecret = "gizli", clearWebhookSecret = false,
            enabledTypes = new[] { "overdue" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var save = await admin.PutAsJsonAsync("/api/v1/settings/notifications", new
        {
            smtpEnabled = true, smtpHost = "smtp.okul.test", smtpPort = 587, smtpUseSsl = true,
            smtpUser = "kutuphane", smtpPassword = "cok-gizli-smtp-parolasi", clearSmtpPassword = false,
            smtpFromEmail = "kutuphane@okul.test", smtpFromName = "Okul",
            webhookEnabled = true, webhookUrl = "https://discord.com/api/webhooks/1/abc",
            webhookSecret = "cok-gizli-webhook", clearWebhookSecret = false,
            enabledTypes = new[] { "dueSoon", "overdue" }
        });
        Assert.Equal(HttpStatusCode.NoContent, save.StatusCode);

        var raw = await admin.GetStringAsync("/api/v1/settings/notifications");
        Assert.DoesNotContain("cok-gizli-smtp-parolasi", raw);
        Assert.DoesNotContain("cok-gizli-webhook", raw);
        var dto = System.Text.Json.JsonSerializer.Deserialize<ExternalNotifDto>(raw, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.True(dto!.HasSmtpPassword);
        Assert.True(dto.HasWebhookSecret);

        // Boş parola ile güncellemede mevcut parola korunur.
        var keep = await admin.PutAsJsonAsync("/api/v1/settings/notifications", new
        {
            smtpEnabled = true, smtpHost = "smtp.okul.test", smtpPort = 587, smtpUseSsl = true,
            smtpUser = "kutuphane", smtpPassword = "", clearSmtpPassword = false,
            smtpFromEmail = "kutuphane@okul.test", smtpFromName = "Okul",
            webhookEnabled = true, webhookUrl = "https://discord.com/api/webhooks/1/abc",
            webhookSecret = "", clearWebhookSecret = false,
            enabledTypes = new[] { "dueSoon", "overdue" }
        });
        Assert.Equal(HttpStatusCode.NoContent, keep.StatusCode);
        Assert.True((await admin.GetFromJsonAsync<ExternalNotifDto>("/api/v1/settings/notifications"))!.HasSmtpPassword);

        // Açık temizle bayrağı parolayı siler.
        var clear = await admin.PutAsJsonAsync("/api/v1/settings/notifications", new
        {
            smtpEnabled = false, smtpHost = "smtp.okul.test", smtpPort = 587, smtpUseSsl = true,
            smtpUser = "kutuphane", smtpPassword = (string?)null, clearSmtpPassword = true,
            smtpFromEmail = "kutuphane@okul.test", smtpFromName = "Okul",
            webhookEnabled = false, webhookUrl = (string?)null,
            webhookSecret = (string?)null, clearWebhookSecret = true,
            enabledTypes = new[] { "overdue" }
        });
        Assert.Equal(HttpStatusCode.NoContent, clear.StatusCode);
        var afterClear = await admin.GetFromJsonAsync<ExternalNotifDto>("/api/v1/settings/notifications");
        Assert.False(afterClear!.HasSmtpPassword);
        Assert.False(afterClear.HasWebhookSecret);
    }
}
