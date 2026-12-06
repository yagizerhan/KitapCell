using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KitapCell.Domain;
using KitapCell.Infrastructure.P2p;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace KitapCell.Tests;

[Collection("Api")]
public sealed class P2pTests
{
    private const string AdminEmail = "yonetici@kitapcell.test";
    private const string AdminPassword = "Test-Sifre-12345";
    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private sealed class P2pNodeApp : WebApplicationFactory<Program>
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), $"kitapcell-p2p-{Guid.NewGuid():N}");
        private string? _prevDataDir;
        private string? _prevDisableBg;
        public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? PeerRouter { get; set; }
        public Func<Uri, CancellationToken, Task<WebSocket>>? RelayConnector { get; set; }

        public void PrepareEnvironment()
        {
            Directory.CreateDirectory(_dir);
            _prevDataDir = Environment.GetEnvironmentVariable("KitapCell__DataDir");
            _prevDisableBg = Environment.GetEnvironmentVariable("KitapCell__DisableP2pBackground");
            Environment.SetEnvironmentVariable("KitapCell__DataDir", _dir);
            Environment.SetEnvironmentVariable("KitapCell__DisableP2pBackground", "true");
        }

        public void RestoreEnvironment()
        {
            Environment.SetEnvironmentVariable("KitapCell__DataDir", _prevDataDir);
            Environment.SetEnvironmentVariable("KitapCell__DisableP2pBackground", _prevDisableBg);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Directory.CreateDirectory(_dir);
            builder.UseEnvironment("Production");
            builder.ConfigureServices(services =>
            {
                services.AddHttpClient(P2pSyncService.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => new RoutingHandler(this));
                services.RemoveAll<IRelayWebSocketConnector>();
                services.AddSingleton<IRelayWebSocketConnector>(new DelegateRelayConnector(this));
            });
        }

        private sealed class DelegateRelayConnector(P2pNodeApp owner) : IRelayWebSocketConnector
        {
            public Task<WebSocket> ConnectAsync(Uri uri, CancellationToken ct) =>
                owner.RelayConnector is not null
                    ? owner.RelayConnector(uri, ct)
                    : throw new WebSocketException("No test relay configured");
        }

        private sealed class RoutingHandler(P2pNodeApp owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (owner.PeerRouter is null)
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                return owner.PeerRouter(request, cancellationToken);
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { /* temizlik en iyi çaba */ }
        }
    }

    private static async Task<HttpClient> SetupAndLoginAsync(P2pNodeApp app, string libraryName, string adminName)
    {
        HttpClient c;
        app.PrepareEnvironment();
        try
        {
            c = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        }
        finally
        {
            app.RestoreEnvironment();
        }
        c.DefaultRequestHeaders.Add("X-KitapCell", "1");
        var setup = await c.PostAsJsonAsync("/api/v1/setup", new
        {
            profile = "personal",
            libraryName,
            adminName,
            adminEmail = AdminEmail,
            adminPassword = AdminPassword
        });
        Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());
        var login = await c.PostAsJsonAsync("/api/v1/auth/login", new { login = AdminEmail, password = AdminPassword });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        return c;
    }

    private sealed record CategoryRow(int Id, string Name);
    private sealed record CreatedWorkDto(int WorkId, int EditionId);

    [Fact]
    public void P2pCrypto_invite_signing_tamper_detection_and_hmac()
    {
        var now = DateTimeOffset.UtcNow;
        var adminKp = P2pCrypto.GenerateKeyPair();
        var secret = P2pCrypto.GenerateSecret();

        var grant = P2pCrypto.CreateGrantToken(adminKp.PublicKey, adminKp.PrivateKey, P2pPermissions.SocialReader, now, now.AddDays(7));
        var code = P2pCrypto.EncodeInvite(new P2pInvitePayload(1, adminKp.PublicKey, secret, "Test Ağı", "Açıklama", grant, ["http://node-a.p2p"]));

        var parsed = P2pCrypto.ParseAndVerifyInvite(code, now);
        Assert.NotNull(parsed);
        Assert.Equal(P2pPermissions.SocialReader, parsed.Value.Grant.Permissions);
        Assert.Equal("Test Ağı", parsed.Value.Invite.SpaceName);

        // Süresi dolmuş davet reddedilir.
        Assert.Null(P2pCrypto.ParseAndVerifyInvite(code, now.AddDays(8)));

        // Başka bir anahtarla imzalanmış sahte yetki yükseltmesi reddedilir.
        var attackerKp = P2pCrypto.GenerateKeyPair();
        var forgedGrant = P2pCrypto.CreateGrantToken(adminKp.PublicKey, attackerKp.PrivateKey, P2pPermissions.FullAdmin, now, null);
        Assert.Null(P2pCrypto.VerifyGrantToken(forgedGrant, adminKp.PublicKey, now));

        // HMAC-SHA256 doğrulama ve yeniden oynatma penceresi.
        var ts = now.ToUnixTimeSeconds();
        var hmac = P2pCrypto.ComputeRequestHmac(secret, "POST", "/p2p/v1/spaces/abc/sync", ts, grant);
        Assert.True(P2pCrypto.VerifyRequestHmac(secret, "POST", "/p2p/v1/spaces/abc/sync", ts, grant, hmac, now));
        Assert.False(P2pCrypto.VerifyRequestHmac(secret, "POST", "/p2p/v1/spaces/abc/sync", ts - 400, grant, hmac, now));
    }

    [Fact]
    public async Task MultiNode_P2p_sync_eager_metadata_portable_social_and_ondemand_blob_transfer()
    {
        await using var nodeA = new P2pNodeApp();
        await using var nodeB = new P2pNodeApp();

        var clientA = await SetupAndLoginAsync(nodeA, "Okul Kütüphanesi A", "Yönetici Ayşe");
        var clientB = await SetupAndLoginAsync(nodeB, "Ev Kütüphanesi B", "Okur Mehmet");

        // Node B -> http://node-a.p2p istekleri doğrudan Node A'nın ASP.NET Core sunucusuna gider.
        var nodeAWireClient = nodeA.CreateClient();
        nodeB.PeerRouter = async (req, ct) =>
        {
            var forwarded = new HttpRequestMessage(req.Method, req.RequestUri!.PathAndQuery);
            foreach (var h in req.Headers) forwarded.Headers.TryAddWithoutValidation(h.Key, h.Value);
            if (req.Content is not null)
            {
                var bytes = await req.Content.ReadAsByteArrayAsync(ct);
                forwarded.Content = new ByteArrayContent(bytes);
                if (req.Content.Headers.ContentType is not null)
                    forwarded.Content.Headers.ContentType = req.Content.Headers.ContentType;
            }
            return await nodeAWireClient.SendAsync(forwarded, ct);
        };

        // 1. Node A: Yerel kitap + geçerli PDF yükle ve P2P ağına paylaş.
        var catsA = await clientA.GetFromJsonAsync<List<CategoryRow>>("/api/v1/categories");
        var workResA = await clientA.PostAsJsonAsync("/api/v1/works", new
        {
            title = "Satranç",
            authors = new[] { "Stefan Zweig" },
            categoryId = catsA![0].Id,
            description = "Bir gemi yolculuğunda satranç düellosu.",
            language = "tr",
            copies = 0,
            source = "manual"
        });
        Assert.Equal(HttpStatusCode.Created, workResA.StatusCode);
        var workA = (await workResA.Content.ReadFromJsonAsync<CreatedWorkDto>())!;

        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n%%EOF\n");
        using (var form = new MultipartFormDataContent())
        {
            var fileContent = new ByteArrayContent(pdfBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(fileContent, "file", "satranc.pdf");
            var upRes = await clientA.PostAsync($"/api/v1/editions/{workA.EditionId}/files", form);
            Assert.True(upRes.IsSuccessStatusCode, await upRes.Content.ReadAsStringAsync());
        }

        var spaceResA = await clientA.PostAsJsonAsync("/api/v1/p2p/spaces", new
        {
            name = "Okul Okuma Kulübü",
            description = "Ortak katalog ve okuma notları"
        });
        Assert.Equal(HttpStatusCode.Created, spaceResA.StatusCode);
        var spaceA = (await spaceResA.Content.ReadFromJsonAsync<SharedSpaceSummaryDto>(ApiJson))!;

        var pubRes = await clientA.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceA.Id}/publish-work", new { workId = workA.WorkId, includeFile = true });
        Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);

        // 2. Node A: Okuyucu + Sosyal izinli davet kodu üret.
        var invRes = await clientA.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceA.Id}/invites", new
        {
            label = "Kulüp Üyeleri",
            viewCatalog = true,
            downloadFiles = true,
            postSocial = true,
            manageBooks = false,
            admin = false,
            publicEndpointUrl = "http://node-a.p2p"
        });
        Assert.Equal(HttpStatusCode.Created, invRes.StatusCode);
        var invite = (await invRes.Content.ReadFromJsonAsync<SpaceInviteDto>(ApiJson))!;
        Assert.StartsWith("KCP2P-1-", invite.Code);

        // 3. Node B: Kendi cihazında dosyasız bir kitap kaydı + puan/yorum oluştur (sosyal veri).
        var catsB = await clientB.GetFromJsonAsync<List<CategoryRow>>("/api/v1/categories");
        var workResB = await clientB.PostAsJsonAsync("/api/v1/works", new
        {
            title = "Kürk Mantolu Madonna",
            authors = new[] { "Sabahattin Ali" },
            categoryId = catsB![0].Id,
            language = "tr",
            copies = 0,
            source = "manual"
        });
        var workB = (await workResB.Content.ReadFromJsonAsync<CreatedWorkDto>())!;
        var shelfRes = await clientB.PutAsJsonAsync($"/api/v1/me/books/{workB.WorkId}", new
        {
            status = "read",
            rating = 4.5,
            review = "Muhteşem bir klasik, herkese öneririm.",
            isPrivate = false,
            hasSpoilers = false
        });
        Assert.True(shelfRes.IsSuccessStatusCode, await shelfRes.Content.ReadAsStringAsync());

        // 4. Node B davet koduyla katılır -> katalog anında eşitlenir ama dosya henüz indirilmez!
        var joinRes = await clientB.PostAsJsonAsync("/api/v1/p2p/spaces/join", new { inviteCode = invite.Code });
        Assert.Equal(HttpStatusCode.OK, joinRes.StatusCode);
        var spaceB = (await joinRes.Content.ReadFromJsonAsync<SharedSpaceDetailDto>(ApiJson))!;

        Assert.Single(spaceB.Books);
        var syncedBook = spaceB.Books[0];
        Assert.Equal("Satranç", syncedBook.Title);
        Assert.True(syncedBook.HasFile);
        Assert.False(syncedBook.IsDownloaded); // Dosya otomatik indirilmedi!

        // 5. Taşınabilir sosyal kimlik: Node A artık Mehmet'in dosyasız kitap yorumunu ve profilini görüyor!
        var detailA = await clientA.GetFromJsonAsync<SharedSpaceDetailDto>($"/api/v1/p2p/spaces/{spaceA.Id}", ApiJson);
        Assert.NotNull(detailA);
        Assert.Contains(detailA.Members, m => m.DisplayName == "Okur Mehmet");
        Assert.Contains(detailA.SocialEntries, e =>
            e.UserDisplayName == "Okur Mehmet"
            && e.BookTitle == "Kürk Mantolu Madonna"
            && e.Rating == 9
            && e.Review == "Muhteşem bir klasik, herkese öneririm.");

        // 6. İsteğe bağlı dosya indirme: Node B tıkladığında PDF eşten SHA-256 doğrulamalı iner!
        var dlRes = await clientB.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceB.Id}/books/{syncedBook.Id}/download", new { });
        Assert.Equal(HttpStatusCode.OK, dlRes.StatusCode);
        var dl = (await dlRes.Content.ReadFromJsonAsync<DownloadFileResultDto>(ApiJson))!;
        Assert.True(dl.DigitalFileId > 0);
        Assert.Equal(pdfBytes.Length, dl.SizeBytes);

        var detailBAfter = await clientB.GetFromJsonAsync<SharedSpaceDetailDto>($"/api/v1/p2p/spaces/{spaceB.Id}", ApiJson);
        Assert.True(detailBAfter!.Books[0].IsDownloaded);
    }

    [Fact]
    public async Task Permission_enforcement_blocks_file_download_for_social_only_invite()
    {
        await using var nodeA = new P2pNodeApp();
        await using var nodeB = new P2pNodeApp();

        var clientA = await SetupAndLoginAsync(nodeA, "Kütüphane A", "Yönetici");
        var clientB = await SetupAndLoginAsync(nodeB, "Kütüphane B", "Sosyal Üye");

        var nodeAWireClient = nodeA.CreateClient();
        nodeB.PeerRouter = async (req, ct) =>
        {
            var forwarded = new HttpRequestMessage(req.Method, req.RequestUri!.PathAndQuery);
            foreach (var h in req.Headers) forwarded.Headers.TryAddWithoutValidation(h.Key, h.Value);
            if (req.Content is not null)
            {
                var bytes = await req.Content.ReadAsByteArrayAsync(ct);
                forwarded.Content = new ByteArrayContent(bytes);
                if (req.Content.Headers.ContentType is not null)
                    forwarded.Content.Headers.ContentType = req.Content.Headers.ContentType;
            }
            return await nodeAWireClient.SendAsync(forwarded, ct);
        };

        var catsA = await clientA.GetFromJsonAsync<List<CategoryRow>>("/api/v1/categories");
        var workA = (await (await clientA.PostAsJsonAsync("/api/v1/works", new
        {
            title = "Gizli Dosyalı Kitap",
            authors = new[] { "Yazar" },
            categoryId = catsA![0].Id,
            language = "tr",
            copies = 0,
            source = "manual"
        })).Content.ReadFromJsonAsync<CreatedWorkDto>())!;

        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n");
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(pdfBytes), "file", "gizli.pdf");
            await clientA.PostAsync($"/api/v1/editions/{workA.EditionId}/files", form);
        }

        var spaceA = (await (await clientA.PostAsJsonAsync("/api/v1/p2p/spaces", new { name = "Sadece Sosyal Ağ" }))
            .Content.ReadFromJsonAsync<SharedSpaceSummaryDto>(ApiJson))!;
        await clientA.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceA.Id}/publish-work", new { workId = workA.WorkId, includeFile = true });

        // DownloadFiles = false olan davet kodu
        var invite = (await (await clientA.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceA.Id}/invites", new
        {
            label = "Yalnızca Katalog ve Sosyal",
            viewCatalog = true,
            downloadFiles = false,
            postSocial = true,
            manageBooks = false,
            admin = false,
            publicEndpointUrl = "http://node-a.p2p"
        })).Content.ReadFromJsonAsync<SpaceInviteDto>(ApiJson))!;

        var spaceB = (await (await clientB.PostAsJsonAsync("/api/v1/p2p/spaces/join", new { inviteCode = invite.Code }))
            .Content.ReadFromJsonAsync<SharedSpaceDetailDto>(ApiJson))!;
        Assert.Single(spaceB.Books);

        // Dosya indirme 403 Forbidden dönmeli!
        var dlRes = await clientB.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceB.Id}/books/{spaceB.Books[0].Id}/download", new { });
        Assert.Equal(HttpStatusCode.Forbidden, dlRes.StatusCode);
    }

    private static byte[] CreateSampleCoverJpeg()
    {
        using var bmp = new SKBitmap(200, 300);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(40, 90, 140));
            using var paint = new SKPaint { Color = SKColors.White };
            canvas.DrawRect(20, 40, 160, 220, paint);
        }
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, 85);
        return data.ToArray();
    }

    [Fact]
    public async Task DoubleCgnat_E2eeRelay_syncs_metadata_covers_social_and_blob_without_direct_connectivity()
    {
        // 3 bağımsız sunucu: kör Relay sunucusu (hiçbir kitap/anahtar bilmez) + CGNAT arkasındaki Node A ve Node B.
        // Node A ile Node B arasında DOĞRUDAN HTTP BAĞLANTISI YOKTUR (PeerRouter = null)!
        await using var relayServer = new P2pNodeApp();
        await using var nodeA = new P2pNodeApp();
        await using var nodeB = new P2pNodeApp();

        // Relay sunucusunu başlat (kurulum bile gerekmez; tamamen kör WebSocket odası).
        relayServer.PrepareEnvironment();
        try { _ = relayServer.CreateClient(); }
        finally { relayServer.RestoreEnvironment(); }

        Task<WebSocket> ConnectToRelay(Uri uri, CancellationToken ct)
        {
            var wsClient = relayServer.Server.CreateWebSocketClient();
            var target = new Uri(relayServer.Server.BaseAddress, uri.PathAndQuery);
            return wsClient.ConnectAsync(target, ct);
        }

        nodeA.RelayConnector = ConnectToRelay;
        nodeB.RelayConnector = ConnectToRelay;

        var clientA = await SetupAndLoginAsync(nodeA, "CGNAT Ev A", "Yönetici Zeynep");
        var clientB = await SetupAndLoginAsync(nodeB, "CGNAT Ev B", "Okur Can");

        // 1. Node A: Kapak + PDF içeren kitap ekle ve relay'li ortak kütüphane oluştur.
        var catsA = await clientA.GetFromJsonAsync<List<CategoryRow>>("/api/v1/categories");
        var workA = (await (await clientA.PostAsJsonAsync("/api/v1/works", new
        {
            title = "Simyacı",
            authors = new[] { "Paulo Coelho" },
            categoryId = catsA![0].Id,
            description = "Kendi kişisel menkıbesini arayan çobanın hikâyesi.",
            language = "tr",
            copies = 0,
            source = "manual"
        })).Content.ReadFromJsonAsync<CreatedWorkDto>())!;

        // Kapak yükle
        var coverJpeg = CreateSampleCoverJpeg();
        using (var coverForm = new MultipartFormDataContent())
        {
            var cc = new ByteArrayContent(coverJpeg);
            cc.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            coverForm.Add(cc, "file", "cover.jpg");
            var coverUp = await clientA.PostAsync($"/api/v1/editions/{workA.EditionId}/cover", coverForm);
            Assert.True(coverUp.IsSuccessStatusCode, await coverUp.Content.ReadAsStringAsync());
        }

        // PDF yükle
        var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n%%EOF\n");
        using (var pdfForm = new MultipartFormDataContent())
        {
            var fc = new ByteArrayContent(pdfBytes);
            fc.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            pdfForm.Add(fc, "file", "simyaci.pdf");
            var upRes = await clientA.PostAsync($"/api/v1/editions/{workA.EditionId}/files", pdfForm);
            Assert.True(upRes.IsSuccessStatusCode, await upRes.Content.ReadAsStringAsync());
        }

        var spaceA = (await (await clientA.PostAsJsonAsync("/api/v1/p2p/spaces", new
        {
            name = "CGNAT Ötesi Okuma Ağı",
            relayUrls = new[] { "http://relay.p2p" }
        })).Content.ReadFromJsonAsync<SharedSpaceSummaryDto>(ApiJson))!;

        var pubBook = (await (await clientA.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceA.Id}/publish-work",
            new { workId = workA.WorkId, includeFile = true })).Content.ReadFromJsonAsync<SharedSpaceBookDto>(ApiJson))!;
        Assert.NotNull(pubBook.CoverSha256);
        Assert.True(pubBook.HasLocalCover);

        // Davet kodunda doğrudan IP yok; yalnızca CGNAT relay adresi gömülü!
        var invite = (await (await clientA.PostAsJsonAsync($"/api/v1/p2p/spaces/{spaceA.Id}/invites", new
        {
            label = "CGNAT Okuyucuları",
            viewCatalog = true,
            downloadFiles = true,
            postSocial = true,
            manageBooks = false,
            admin = false
        })).Content.ReadFromJsonAsync<SpaceInviteDto>(ApiJson))!;

        // 2. Node B: Önce kapaksız (downloadCovers = false) katıl -> başlık gelir ama kapak İNDİRİLMEZ!
        var joinedNoCover = (await (await clientB.PostAsJsonAsync("/api/v1/p2p/spaces/join",
            new { inviteCode = invite.Code, downloadCovers = false })).Content.ReadFromJsonAsync<SharedSpaceDetailDto>(ApiJson))!;
        Assert.Single(joinedNoCover.Books);
        Assert.Equal("Simyacı", joinedNoCover.Books[0].Title);
        Assert.NotNull(joinedNoCover.Books[0].CoverSha256);
        Assert.False(joinedNoCover.Books[0].HasLocalCover);
        Assert.False(joinedNoCover.SyncCovers);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/p2p/spaces/{joinedNoCover.Id}/covers/{joinedNoCover.Books[0].CoverSha256}")).StatusCode);

        // 3. Node B: Kapak indirmeyi aç + eşitle -> kapak küçük resmi kör E2EE relay üzerinden gelir!
        var patchRes = await clientB.PatchAsJsonAsync($"/api/v1/p2p/spaces/{joinedNoCover.Id}", new { syncCovers = true });
        Assert.Equal(HttpStatusCode.NoContent, patchRes.StatusCode);
        var syncRes = await clientB.PostAsJsonAsync($"/api/v1/p2p/spaces/{joinedNoCover.Id}/sync", new { });
        Assert.Equal(HttpStatusCode.OK, syncRes.StatusCode);

        var detailBWithCover = await clientB.GetFromJsonAsync<SharedSpaceDetailDto>($"/api/v1/p2p/spaces/{joinedNoCover.Id}", ApiJson);
        Assert.True(detailBWithCover!.Books[0].HasLocalCover);
        var coverGet = await clientB.GetAsync($"/api/v1/p2p/spaces/{joinedNoCover.Id}/covers/{detailBWithCover.Books[0].CoverSha256}");
        Assert.Equal(HttpStatusCode.OK, coverGet.StatusCode);
        Assert.Equal("image/jpeg", coverGet.Content.Headers.ContentType?.MediaType);

        // 4. Node B: E-kitap PDF dosyasını da doğrudan bağlantı olmadan kör E2EE relay üzerinden indir!
        var dlRes = await clientB.PostAsJsonAsync($"/api/v1/p2p/spaces/{joinedNoCover.Id}/books/{detailBWithCover.Books[0].Id}/download", new { });
        Assert.Equal(HttpStatusCode.OK, dlRes.StatusCode);
        var dl = (await dlRes.Content.ReadFromJsonAsync<DownloadFileResultDto>(ApiJson))!;
        Assert.Equal(pdfBytes.Length, dl.SizeBytes);
    }
}
