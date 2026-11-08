using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

/// <summary>
/// OPDS 1.2 katalog akışı (/opds): KOReader, Moon+ Reader, Thorium, Calibre gibi okuyucular
/// kütüphanedeki e-kitapları gezip indirebilir. Bu uygulamalar çerez değil HTTP Basic kullanır;
/// bu yüzden /opds altında Basic kimlik doğrulama vardır (misafir okuma açıksa gerekmez).
/// </summary>
public static class OpdsEndpoints
{
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace Opds = "http://opds-spec.org/2010/catalog";
    private static readonly XNamespace Dc = "http://purl.org/dc/terms/";
    private static readonly XNamespace OpenSearch = "http://a9.com/-/spec/opensearch/1.1/";
    private const string NavType = "application/atom+xml;profile=opds-catalog;kind=navigation";
    private const string AcqType = "application/atom+xml;profile=opds-catalog;kind=acquisition";
    private const int PageSize = 50;

    public static void MapOpdsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/opds").WithTags("OPDS").ExcludeFromDescription();

        g.MapGet("/", async (HttpContext http, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (await Gate(http, settings) is { } denied) return denied;
            var name = await settings.GetAsync(SettingsStore.NameKey, "KitapCell");
            var feed = Feed("urn:kitapcell:root", name, "/opds", NavType);
            feed.Add(Link("search", "/opds/search.xml", "application/opensearchdescription+xml"));
            feed.Add(NavEntry("urn:kitapcell:new", "Yeni eklenenler", "En son eklenen e-kitaplar", "/opds/new"));
            feed.Add(NavEntry("urn:kitapcell:all", "Bütün e-kitaplar", "Ada göre", "/opds/all"));
            feed.Add(NavEntry("urn:kitapcell:categories", "Kategoriler", "Kategoriye göre gez", "/opds/categories"));
            return Xml(feed, NavType);
        });

        g.MapGet("/new", async (HttpContext http, KitapCellDbContext db, SettingsStore settings) =>
            await Gate(http, settings) ?? await Acquisition(db, "urn:kitapcell:new", "Yeni eklenenler", "/opds/new",
                Digital(db).OrderByDescending(w => w.CreatedAt), 1));

        g.MapGet("/all", async (int? page, HttpContext http, KitapCellDbContext db, SettingsStore settings) =>
            await Gate(http, settings) ?? await Acquisition(db, "urn:kitapcell:all", "Bütün e-kitaplar", "/opds/all",
                Digital(db).OrderBy(w => w.Title), page ?? 1));

        g.MapGet("/categories", async (HttpContext http, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (await Gate(http, settings) is { } denied) return denied;
            var cats = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder)
                .Select(c => new { c.Id, c.Name, Count = db.Works.Count(w => w.CategoryId == c.Id && w.Editions.Any(e => e.Files.Any())) })
                .Where(c => c.Count > 0).ToListAsync();
            var feed = Feed("urn:kitapcell:categories", "Kategoriler", "/opds/categories", NavType);
            foreach (var c in cats)
                feed.Add(NavEntry($"urn:kitapcell:category:{c.Id}", c.Name, $"{c.Count} e-kitap", $"/opds/category/{c.Id}"));
            return Xml(feed, NavType);
        });

        g.MapGet("/category/{id:int}", async (int id, int? page, HttpContext http, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (await Gate(http, settings) is { } denied) return denied;
            var name = await db.Categories.Where(c => c.Id == id).Select(c => c.Name).FirstOrDefaultAsync();
            if (name is null) return Results.NotFound();
            return await Acquisition(db, $"urn:kitapcell:category:{id}", name, $"/opds/category/{id}",
                Digital(db).Where(w => w.CategoryId == id).OrderBy(w => w.Title), page ?? 1);
        });

        g.MapGet("/search.xml", () =>
        {
            XNamespace os = OpenSearch;
            var doc = new XElement(os + "OpenSearchDescription",
                new XElement(os + "ShortName", "KitapCell"),
                new XElement(os + "Description", "KitapCell e-kitap araması"),
                new XElement(os + "InputEncoding", "UTF-8"),
                new XElement(os + "OutputEncoding", "UTF-8"),
                new XElement(os + "Url", new XAttribute("type", AcqType), new XAttribute("template", "/opds/search?q={searchTerms}")));
            return Xml(doc, "application/opensearchdescription+xml");
        });

        g.MapGet("/search", async (string? q, int? page, HttpContext http, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (await Gate(http, settings) is { } denied) return denied;
            var query = Digital(db);
            foreach (var word in TextFold.Fold(q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var pattern = $"%{word}%";
                query = query.Where(w => EF.Functions.Like(w.SearchText, pattern));
            }
            return await Acquisition(db, "urn:kitapcell:search", $"Arama: {q}", $"/opds/search?q={Uri.EscapeDataString(q ?? "")}",
                query.OrderBy(w => w.Title), page ?? 1);
        });

        g.MapGet("/files/{id:int}", async (int id, HttpContext http, KitapCellDbContext db, SettingsStore settings, FileStore files) =>
        {
            if (await Gate(http, settings, needRead: true) is { } denied) return denied;
            var row = await db.DigitalFiles.AsNoTracking().Include(f => f.Edition).ThenInclude(e => e!.Work)
                .FirstOrDefaultAsync(f => f.Id == id);
            var full = row is null ? null : files.Resolve(row.RelativePath);
            if (row is null || full is null) return Results.NotFound();
            var ext = row.Format == FileFormat.Pdf ? "pdf" : "epub";
            var type = row.Format == FileFormat.Pdf ? "application/pdf" : "application/epub+zip";
            return Results.File(full, type, $"{SafeName(row.Edition!.Work!.Title)}.{ext}", enableRangeProcessing: true);
        });

        g.MapGet("/covers/{editionId:int}", async (int editionId, HttpContext http, KitapCellDbContext db, SettingsStore settings,
            KitapCell.Application.Catalog.ICoverStore covers) =>
        {
            if (await Gate(http, settings) is { } denied) return denied;
            var path = await db.Editions.AsNoTracking().Where(e => e.Id == editionId).Select(e => e.CoverPath).FirstOrDefaultAsync();
            var full = covers.Resolve(path);
            if (full is null) return Results.NotFound();
            var type = Path.GetExtension(full) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
            return Results.File(full, type);
        });
    }

    private static IQueryable<Work> Digital(KitapCellDbContext db) =>
        db.Works.AsNoTracking().Where(w => w.Editions.Any(e => e.Files.Any()));

    private static async Task<IResult> Acquisition(KitapCellDbContext db, string id, string title, string self,
        IQueryable<Work> query, int page)
    {
        page = Math.Max(1, page);
        var total = await query.CountAsync();
        var works = await query.Skip((page - 1) * PageSize).Take(PageSize)
            .Select(w => new
            {
                w.Id, w.Title, w.Description, w.Language, w.UpdatedAt, Category = w.Category!.Name,
                Authors = w.Authors.OrderBy(a => a.Position).Select(a => a.Author!.Name).ToList(),
                Cover = w.Editions.Where(e => e.CoverPath != null).Select(e => (int?)e.Id).FirstOrDefault(),
                Files = w.Editions.SelectMany(e => e.Files).Select(f => new { f.Id, f.Format, f.SizeBytes }).ToList()
            })
            .ToListAsync();

        var feed = Feed(id, title, self, AcqType);
        var sep = self.Contains('?') ? '&' : '?';
        if (page > 1) feed.Add(Link("previous", $"{self}{sep}page={page - 1}", AcqType));
        if (page * PageSize < total) feed.Add(Link("next", $"{self}{sep}page={page + 1}", AcqType));
        feed.Add(new XElement(OpenSearch + "totalResults", total));

        foreach (var w in works)
        {
            var entry = new XElement(Atom + "entry",
                new XElement(Atom + "id", $"urn:kitapcell:work:{w.Id}"),
                new XElement(Atom + "title", w.Title),
                new XElement(Atom + "updated", w.UpdatedAt.ToString("o")),
                w.Authors.Select(a => new XElement(Atom + "author", new XElement(Atom + "name", a))),
                new XElement(Dc + "language", w.Language),
                new XElement(Atom + "category", new XAttribute("term", w.Category), new XAttribute("label", w.Category)));
            if (!string.IsNullOrWhiteSpace(w.Description))
                entry.Add(new XElement(Atom + "summary", new XAttribute("type", "text"), w.Description));
            if (w.Cover is { } c)
            {
                entry.Add(Link("http://opds-spec.org/image", $"/opds/covers/{c}", "image/jpeg"));
                entry.Add(Link("http://opds-spec.org/image/thumbnail", $"/opds/covers/{c}", "image/jpeg"));
            }
            foreach (var f in w.Files)
            {
                var link = Link("http://opds-spec.org/acquisition/open-access", $"/opds/files/{f.Id}",
                    f.Format == FileFormat.Pdf ? "application/pdf" : "application/epub+zip");
                link.Add(new XAttribute("length", f.SizeBytes));
                entry.Add(link);
            }
            feed.Add(entry);
        }
        return Xml(feed, AcqType);
    }

    private static XElement Feed(string id, string title, string self, string type) =>
        new(Atom + "feed",
            new XAttribute(XNamespace.Xmlns + "opds", Opds),
            new XAttribute(XNamespace.Xmlns + "dc", Dc),
            new XAttribute(XNamespace.Xmlns + "opensearch", OpenSearch),
            new XElement(Atom + "id", id),
            new XElement(Atom + "title", title),
            new XElement(Atom + "updated", DateTimeOffset.UtcNow.ToString("o")),
            new XElement(Atom + "author", new XElement(Atom + "name", "KitapCell")),
            Link("self", self, type),
            Link("start", "/opds", NavType));

    private static XElement NavEntry(string id, string title, string content, string href) =>
        new(Atom + "entry",
            new XElement(Atom + "id", id),
            new XElement(Atom + "title", title),
            new XElement(Atom + "updated", DateTimeOffset.UtcNow.ToString("o")),
            new XElement(Atom + "content", new XAttribute("type", "text"), content),
            Link("subsection", href, href.Contains("categories") ? NavType : AcqType));

    private static XElement Link(string rel, string href, string type) =>
        new(Atom + "link", new XAttribute("rel", rel), new XAttribute("href", href), new XAttribute("type", type));

    private static IResult Xml(XElement root, string type) =>
        Results.Text(new XDocument(new XDeclaration("1.0", "utf-8", null), root).Declaration + "\n" + root, type + "; charset=utf-8", Encoding.UTF8);

    private static string SafeName(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string(s.Select(ch => bad.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return clean.Length == 0 ? "kitap" : clean[..Math.Min(clean.Length, 120)];
    }

    // ── Kimlik: çerez varsa o, yoksa HTTP Basic; misafir erişimi açıksa gerekmez ──────

    private static async Task<IResult?> Gate(HttpContext http, SettingsStore settings, bool needRead = false)
    {
        var guest = await settings.GetAsync(CatalogEndpoints.GuestAccessKey, GuestAccess.None);
        if (guest >= (needRead ? GuestAccess.Read : GuestAccess.Catalog)) return null;
        if (http.User.HasClaim(AuthClaims.Permission, Permissions.CatalogRead)) return null;
        if (await BasicAuth.TryAsync(http)) return null;
        http.Response.Headers.WWWAuthenticate = "Basic realm=\"KitapCell\", charset=\"UTF-8\"";
        return Results.StatusCode(StatusCodes.Status401Unauthorized);
    }
}

/// <summary>
/// /opds için HTTP Basic. PBKDF2 doğrulaması pahalı olduğundan başarılı giriş 10 dk önbellekte tutulur
/// (anahtar: kullanıcı + şifre özeti + güvenlik damgası; şifre/rol değişince geçersizleşir).
/// Bir IP'den 5 dakikada 10 hatalı deneme olursa o IP 5 dakika reddedilir.
/// </summary>
internal static class BasicAuth
{
    private static readonly ConcurrentDictionary<string, DateTimeOffset> Verified = new();
    private static readonly ConcurrentDictionary<string, (int Count, DateTimeOffset Since)> Failures = new();
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public static async Task<bool> TryAsync(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return false;
        string login, password;
        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(header[6..].Trim()));
            var colon = raw.IndexOf(':');
            if (colon <= 0) return false;
            (login, password) = (raw[..colon].Trim(), raw[(colon + 1)..]);
        }
        catch (FormatException) { return false; }

        var now = DateTimeOffset.UtcNow;
        var ip = http.Connection.RemoteIpAddress?.ToString() ?? "?";
        if (Failures.TryGetValue(ip, out var f) && now - f.Since < Window && f.Count >= 10) return false;

        var db = http.RequestServices.GetRequiredService<KitapCellDbContext>();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == login.ToLower() || u.MemberNo == login);
        if (user is null || user.Status != UserStatus.Active || user.MustChangePassword)
        {
            Fail(ip, now);
            return false;
        }

        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{user.Id}\n{user.SecurityStamp}\n{password}")));
        if (!(Verified.TryGetValue(key, out var until) && until > now))
        {
            var hasher = http.RequestServices.GetRequiredService<IPasswordHasher<User>>();
            if (hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
            {
                Fail(ip, now);
                return false;
            }
            Verified[key] = now + CacheFor;
            if (Verified.Count > 1000) foreach (var old in Verified.Where(kv => kv.Value < now)) Verified.TryRemove(old.Key, out _);
        }
        Failures.TryRemove(ip, out _);
        if (!Roles.EffectivePermissions(user).Contains(Permissions.CatalogRead)) return false;
        http.User = AuthClaims.Build(user);
        return true;
    }

    private static void Fail(string ip, DateTimeOffset now) =>
        Failures.AddOrUpdate(ip, (1, now), (_, old) => now - old.Since > Window ? (1, now) : (old.Count + 1, old.Since));
}
