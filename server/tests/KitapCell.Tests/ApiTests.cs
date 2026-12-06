using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace KitapCell.Tests;

/// <summary>
/// Uçtan uca API testleri: gerçek sunucu (bellekte), geçici veri klasörü.
/// Kurulum → giriş → yetki → CSRF → güvenlik başlıkları → OPDS.
/// </summary>
[Collection("Api")]
public sealed class ApiTests : IClassFixture<ApiTests.App>
{
    public sealed class App : WebApplicationFactory<Program>
    {
        public string DataDir { get; } = Path.Combine(Path.GetTempPath(), "kc-api-" + Guid.NewGuid().ToString("N"));

        public App() => Environment.SetEnvironmentVariable("KitapCell__DataDir", DataDir);

        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Testing");

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(DataDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private const string AdminEmail = "yonetici@kitapcell.test";
    private const string AdminPassword = "Test-Sifre-12345";
    private readonly App _app;

    public ApiTests(App app) => _app = app;

    private HttpClient Client(bool csrf = true)
    {
        var c = _app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        if (csrf) c.DefaultRequestHeaders.Add("X-KitapCell", "1");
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

    [Fact]
    public async Task Health_is_public_and_api_requires_login()
    {
        var c = Client();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health")).StatusCode);
        await AdminAsync(); // kurulum yapılmış olsun
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync("/api/v1/works")).StatusCode);
    }

    [Fact]
    public async Task New_reading_and_catalog_endpoints_answer()
    {
        var c = await AdminAsync();
        var cats = await c.GetFromJsonAsync<List<IdDto>>("/api/v1/categories");
        var created = await c.PostAsJsonAsync("/api/v1/works", new
        {
            title = "Uç Testi " + Guid.NewGuid().ToString("N")[..6], authors = new[] { "Deneme Yazar" }, categoryId = cats![0].Id,
            language = "tr", copies = 1, source = "manual", series = "Uç Serisi", seriesIndex = 1, tags = new[] { "uç", "deneme" }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var workId = (await created.Content.ReadFromJsonAsync<CreatedWorkDto>())!.WorkId;

        var set = await c.PutAsJsonAsync($"/api/v1/me/books/{workId}", new { status = "read", rating = 3.5, review = "iyi", isPrivate = false, hasSpoilers = true });
        Assert.True(set.IsSuccessStatusCode, await set.Content.ReadAsStringAsync());
        var list = await c.PostAsJsonAsync("/api/v1/me/lists", new { name = "Uç listesi", isPublic = true });
        var listId = (await list.Content.ReadFromJsonAsync<IdDto>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/me/lists/{listId}/items", new { workId })).StatusCode);

        foreach (var url in new[]
        {
            "/api/v1/tags", "/api/v1/series", $"/api/v1/works/{workId}", $"/api/v1/works/{workId}/related", $"/api/v1/works/{workId}/reviews",
            "/api/v1/me/lists", "/api/v1/lists", $"/api/v1/lists/{listId}", "/api/v1/me/stats", "/api/v1/me/stats?year=2026",
            "/api/v1/me/annotations", "/api/v1/me/annotations?format=md", "/api/v1/me/export.csv", "/api/v1/me/books",
            "/api/v1/works?sort=series&tagId=1", "/api/v1/authors/1",
            "/api/v1/me/notifications", "/api/v1/me/notifications/unread", "/api/v1/me/social", "/api/v1/feed", "/api/v1/feed?scope=all",
            "/api/v1/people", "/api/v1/people?q=Test", "/api/v1/people/1", "/api/v1/loans/due", "/api/v1/files/import/folder", "/api/v1/me/data.json"
        })
        {
            var res = await c.GetAsync(url);
            Assert.True(res.StatusCode == HttpStatusCode.OK, $"{url} → {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        }
        var tags = await c.GetStringAsync("/api/v1/tags");
        Assert.Contains("deneme", tags);
    }

    [Fact]
    public async Task Koreader_sync_needs_its_own_password_and_round_trips_progress()
    {
        var c = await AdminAsync();
        var enable = await c.PostAsync("/api/v1/me/kosync", null);
        var creds = await enable.Content.ReadFromJsonAsync<KosyncCreds>();
        Assert.NotNull(creds);
        var md5 = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(creds.Password)));

        var ko = _app.CreateClient();
        ko.DefaultRequestHeaders.Add("x-auth-user", creds.Username);
        ko.DefaultRequestHeaders.Add("x-auth-key", md5);
        Assert.Equal(HttpStatusCode.OK, (await ko.GetAsync("/kosync/users/auth")).StatusCode);

        var wrong = _app.CreateClient();
        wrong.DefaultRequestHeaders.Add("x-auth-user", creds.Username);
        wrong.DefaultRequestHeaders.Add("x-auth-key", Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData("Test-Sifre-12345"u8.ToArray())));
        Assert.Equal(HttpStatusCode.Unauthorized, (await wrong.GetAsync("/kosync/users/auth")).StatusCode);

        var put = await ko.PutAsJsonAsync("/kosync/syncs/progress", new { document = "0123456789abcdef0123456789abcdef", progress = "/body/DocFragment[3]/body/p[5]/text().0", percentage = 0.42, device = "Kobo", device_id = "K1" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var got = await ko.GetStringAsync("/kosync/syncs/progress/0123456789ABCDEF0123456789ABCDEF");
        Assert.Contains("DocFragment[3]", got);
        Assert.Contains("0.42", got);
        Assert.Equal("{}", await ko.GetStringAsync("/kosync/syncs/progress/ffffffffffffffffffffffffffffffff"));
    }

    private sealed record KosyncCreds(string Username, string Password);

    private sealed record IdDto(int Id);
    private sealed record CreatedWorkDto(int WorkId);

    [Fact]
    public async Task Changing_requests_without_csrf_header_are_rejected()
    {
        var c = Client(csrf: false);
        var res = await c.PostAsJsonAsync("/api/v1/auth/login", new { login = AdminEmail, password = AdminPassword });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var res = await Client().GetAsync("/api/v1/setup/status");
        Assert.Contains("default-src 'self'", res.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Setup_cannot_run_twice()
    {
        await AdminAsync();
        var again = await Client().PostAsJsonAsync("/api/v1/setup", new
        {
            profile = "personal", libraryName = "Ele geçirme", adminName = "Saldırgan", adminEmail = "x@x.test", adminPassword = "12345678x"
        });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Member_cannot_reach_admin_endpoints_and_must_change_temporary_password()
    {
        var admin = await AdminAsync();
        var no = "T" + Random.Shared.Next(100000, 999999);
        var created = await admin.PostAsJsonAsync("/api/v1/members", new { displayName = "Deneme Üye", memberNo = no, role = "member" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var temp = (await created.Content.ReadFromJsonAsync<CreatedMemberDto>())!.TemporaryPassword;

        var member = Client();
        Assert.Equal(HttpStatusCode.NoContent, (await member.PostAsJsonAsync("/api/v1/auth/login", new { login = no, password = temp })).StatusCode);
        // Geçici şifreyle ana API'ye erişim engellenir (önce şifre değiştirilmeli).
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/works")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/v1/auth/me")).StatusCode);

        // Geçici şifre OPDS'te de kabul edilmez (önce değiştirilmeli).
        var opds = Client(csrf: false);
        opds.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{no}:{temp}")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await opds.GetAsync("/opds")).StatusCode);

        // Şifreyi değiştirince üye uçları açılır ama yönetici uçları yine yasaktır.
        const string newPass = "Yeni-Uye-Sifre-123";
        Assert.Equal(HttpStatusCode.NoContent, (await member.PutAsJsonAsync("/api/v1/me/password", new { currentPassword = temp, newPassword = newPass })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.DeleteAsync("/api/v1/works/1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/v1/works")).StatusCode);
    }

    [Fact]
    public async Task Opds_asks_for_basic_auth_and_accepts_valid_credentials()
    {
        await AdminAsync();
        var anon = await Client(csrf: false).GetAsync("/opds");
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        Assert.StartsWith("Basic", anon.Headers.WwwAuthenticate.ToString());

        var c = Client(csrf: false);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{AdminEmail}:{AdminPassword}")));
        var feed = await c.GetAsync("/opds");
        Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
        Assert.Contains("opds-catalog", feed.Content.Headers.ContentType!.ToString());
        Assert.Contains("Test Kütüphanesi", await feed.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Fresh_install_has_default_categories_and_book_can_be_added_and_deleted()
    {
        var admin = await AdminAsync();
        var cats = await admin.GetFromJsonAsync<List<CategoryRow>>("/api/v1/categories");
        Assert.True(cats!.Count >= 5);
        var add = await admin.PostAsJsonAsync("/api/v1/works", new
        {
            title = "Test Kitabı", subtitle = (string?)null, authors = new[] { "Test Yazar" }, categoryId = cats[0].Id,
            description = (string?)null, language = "tr", firstPublishedYear = 2020, isbn = (string?)null, publisher = (string?)null,
            publishedYear = 2020, pageCount = 100, copies = 1, location = "A-1", source = "manual", coverUrl = (string?)null
        });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        var workId = (await add.Content.ReadFromJsonAsync<CreatedBook>())!.WorkId;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/works/{workId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/works/{workId}")).StatusCode);

        // Silme denetim günlüğüne yazıldı.
        var audit = await admin.GetStringAsync("/api/v1/audit?action=catalog.work.delete");
        Assert.Contains("catalog.work.delete", audit);
    }

    [Fact]
    public async Task Catalog_sorts_pages_exports_and_inventory_marks_lost()
    {
        var admin = await AdminAsync();
        var cats = await admin.GetFromJsonAsync<List<CategoryRow>>("/api/v1/categories");
        foreach (var title in new[] { "Zeytin", "Çalıkuşu", "Ağaç" })
        {
            var r = await admin.PostAsJsonAsync("/api/v1/works", new
            {
                title, subtitle = (string?)null, authors = new[] { "Yazar" }, categoryId = cats![0].Id, description = (string?)null,
                language = "tr", firstPublishedYear = 2000, isbn = (string?)null, publisher = (string?)null, publishedYear = 2000,
                pageCount = 1, copies = 1, location = "S-1", source = "manual", coverUrl = (string?)null
            });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        }

        // Türkçe sıralama: Ağaç, Çalıkuşu, Zeytin (Ç, Z'den sonra değil C yanında).
        var page = await admin.GetFromJsonAsync<PagedTitles>("/api/v1/works?sort=title&pageSize=200");
        var titles = page!.Items.Select(i => i.Title).Where(t => t is "Zeytin" or "Çalıkuşu" or "Ağaç").ToList();
        Assert.Equal(["Ağaç", "Çalıkuşu", "Zeytin"], titles);
        var first = await admin.GetFromJsonAsync<PagedTitles>("/api/v1/works?sort=title&pageSize=1&page=2");
        Assert.Single(first!.Items);

        var csv = await admin.GetAsync("/api/v1/works/export.csv");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var text = await csv.Content.ReadAsStringAsync();
        Assert.Contains("Çalıkuşu", text);
        Assert.StartsWith("Barkod;Kitap", text.TrimStart('﻿'));

        var inv = await admin.GetFromJsonAsync<List<InvRow>>("/api/v1/inventory");
        var zeytin = inv!.First(c => c.Title == "Zeytin");
        var applied = await admin.PostAsJsonAsync("/api/v1/inventory/apply", new { markLost = new[] { zeytin.Id }, markFound = Array.Empty<int>() });
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        inv = await admin.GetFromJsonAsync<List<InvRow>>("/api/v1/inventory");
        Assert.Equal("lost", inv!.First(c => c.Id == zeytin.Id).Status);
    }

    private sealed record PagedTitles(List<TitleRow> Items, int Total);
    private sealed record TitleRow(string Title);
    private sealed record InvRow(int Id, string Title, string Status);

    private sealed record CategoryRow(int Id, string Name);
    private sealed record CreatedBook(int WorkId);
}
