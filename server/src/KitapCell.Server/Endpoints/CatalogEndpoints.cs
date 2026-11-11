using System.Security.Claims;
using KitapCell.Application.Catalog;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public enum GuestAccess { None = 0, Catalog = 1, Read = 2 }

public enum AvailabilityFilter { Any, Available, OnLoan, Digital }

public sealed record WorkListItem(
    int Id, string Title, IReadOnlyList<string> Authors, string Category, int? Year,
    int CopiesTotal, int CopiesAvailable, bool HasDigital, double RatingAvg, int? CoverEditionId,
    string? Series = null, decimal? SeriesIndex = null);

public sealed record Paged<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed record CopyDto(int Id, string Barcode, string? Location, CopyStatus Status,
    DateTimeOffset? DueAt, bool Overdue, string? Borrower, string? Note);

public sealed record EditionDto(int Id, string? Isbn13, string? Publisher, int? PublishedYear, int? PageCount, bool HasCover,
    IReadOnlyList<CopyDto> Copies, IReadOnlyList<FileDto> Files);

public sealed record FileDto(int Id, FileFormat Format, long SizeBytes);

public sealed record WorkDetail(int Id, string Title, string? Subtitle, IReadOnlyList<string> Authors,
    string Category, string? Description, string Language, int? Year, double RatingAvg, int RatingCount,
    IReadOnlyList<EditionDto> Editions, int CategoryId, int HoldsWaiting, MyWorkStatus? Me,
    SeriesRef? Series, IReadOnlyList<TagDto> Tags, IReadOnlyList<AuthorRef> AuthorRefs);

public sealed record AuthorRef(int Id, string Name, AuthorRole Role);

public sealed record SeriesRef(int Id, string Name, decimal? Index);

public sealed record TagDto(int Id, string Name, int WorkCount);

public sealed record SeriesDto(int Id, string Name, int WorkCount);

/// <summary>Kitap sayfasının altı: aynı seriden, aynı yazardan, "bunu okuyanlar şunları da okudu".</summary>
public sealed record RelatedWorks(IReadOnlyList<WorkListItem> Series, IReadOnlyList<WorkListItem> SameAuthor, IReadOnlyList<WorkListItem> ReadersAlsoRead);

/// <summary>Giriş yapan kişinin bu kitapla ilişkisi: ayırtması ve kendisindeki ödünç.</summary>
public sealed record MyWorkStatus(HoldDto? Hold, DateTimeOffset? LoanDueAt, MyShelfDto? Shelf);

public sealed record MyShelfDto(ReadingStatus Status, double? Rating, string? Review, bool IsPrivate, bool HasSpoilers,
    IReadOnlyList<ReadThroughDto> Reads);

public sealed record ReadThroughDto(int Id, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, bool Abandoned, ReadFormat Format, int? CurrentPage);

public sealed record CategoryDto(int Id, string Name, string Icon, int WorkCount);

public sealed record IsbnLookupResult(string Isbn13, int? ExistingWorkId, string? ExistingTitle, BookMetadata? Metadata);

public static class CatalogEndpoints
{
    public const string GuestAccessKey = "access.guest";

    public static void MapCatalogEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("").WithTags("Katalog");

        g.MapGet("/works", async (string? q, int? categoryId, string? availability, int? page, int? pageSize, string? sort,
            int? tagId, int? seriesId, int? authorId, ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            // JSON'daki gibi camelCase gelir ("onLoan"); sorgu dizesinde de büyük/küçük harfe duyarsız oku.
            var filter = Enum.TryParse<AvailabilityFilter>(availability, ignoreCase: true, out var f) ? f : AvailabilityFilter.Any;

            var size = Math.Clamp(pageSize ?? 48, 1, 200);
            var p = Math.Max(page ?? 1, 1);
            var query = db.Works.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                var isbn = Isbn.Normalize(term);
                var barcode = term.ToUpperInvariant();
                // Her kelime ayrı ayrı aranır: "ali kurk" → "Kürk Mantolu Madonna · Sabahattin Ali".
                var words = TextFold.Fold(term).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var textQuery = query;
                foreach (var word in words)
                {
                    var pattern = $"%{word}%";
                    textQuery = textQuery.Where(w => EF.Functions.Like(w.SearchText, pattern));
                }
                query = isbn is not null || barcode.StartsWith(CatalogService.BarcodePrefix)
                    ? query.Where(w => w.Editions.Any(e => e.Isbn13 == isbn || e.Copies.Any(c => c.Barcode == barcode)))
                    : textQuery;
            }
            if (categoryId is not null) query = query.Where(w => w.CategoryId == categoryId);
            if (tagId is not null) query = query.Where(w => w.Tags.Any(t => t.TagId == tagId));
            if (seriesId is not null) query = query.Where(w => w.SeriesId == seriesId);
            if (authorId is not null) query = query.Where(w => w.Authors.Any(a => a.AuthorId == authorId));
            query = filter switch
            {
                AvailabilityFilter.Available => query.Where(w => w.Editions.Any(e => e.Copies.Any(c => c.Status == CopyStatus.Available))),
                AvailabilityFilter.OnLoan => query.Where(w => w.Editions.Any(e => e.Copies.Any())
                    && !w.Editions.Any(e => e.Copies.Any(c => c.Status == CopyStatus.Available))),
                AvailabilityFilter.Digital => query.Where(w => w.Editions.Any(e => e.Files.Any())),
                _ => query
            };

            var total = await query.CountAsync();
            // Ada göre sıralamada Türkçe katlanmış metin kullanılır: "Çalıkuşu" C'lerin yanına düşer, Z'den sonraya değil.
            IOrderedQueryable<Work> ordered = sort switch
            {
                "title" => query.OrderBy(w => w.SearchText),
                "author" => query.OrderBy(w => w.AuthorSort).ThenBy(w => w.SearchText),
                "year" => query.OrderByDescending(w => w.FirstPublishedYear).ThenBy(w => w.SearchText),
                "series" => query.OrderBy(w => w.SeriesIndex == null).ThenBy(w => w.SeriesIndex).ThenBy(w => w.FirstPublishedYear).ThenBy(w => w.SearchText),
                // Bayes ortalaması: az puanlı kitaplar 3,5 ortalamaya doğru çekilir; tek 5 yıldız 40 kişinin 4,6'sını geçemez.
                "rating" => query.OrderByDescending(w => (w.RatingAvg * w.RatingCount + 3.5 * 5) / (w.RatingCount + 5)).ThenByDescending(w => w.RatingCount),
                _ => query.OrderByDescending(w => w.CreatedAt).ThenBy(w => w.Title)
            };
            var items = await ordered
                .Skip((p - 1) * size).Take(size)
                .Select(ListItem)
                .ToListAsync();

            return Results.Ok(new Paged<WorkListItem>(items, total, p, size));
        });

        g.MapGet("/works/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db,
            SettingsStore settings, TimeProvider clock) =>
        {
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            var work = await db.Works.AsNoTracking()
                .Include(w => w.Category)
                .Include(w => w.Authors).ThenInclude(a => a.Author)
                .Include(w => w.Editions).ThenInclude(e => e.Copies)
                .Include(w => w.Editions).ThenInclude(e => e.Files)
                .Include(w => w.Series)
                .Include(w => w.Tags).ThenInclude(t => t.Tag)
                .AsSplitQuery()
                .FirstOrDefaultAsync(w => w.Id == id);
            if (work is null) return Results.NotFound();

            var copyIds = work.Editions.SelectMany(e => e.Copies).Select(c => c.Id).ToList();
            var openLoans = await db.Loans.AsNoTracking().Include(l => l.Borrower)
                .Where(l => l.ReturnedAt == null && copyIds.Contains(l.CopyId))
                .ToDictionaryAsync(l => l.CopyId);

            var holdsWaiting = await db.Holds.CountAsync(h => h.WorkId == id && h.CopyId == null && h.FulfilledLoanId == null && h.CancelledAt == null);
            MyWorkStatus? mine = null;
            var myBorrower = user.Identity?.IsAuthenticated == true ? await HoldEndpoints.MyBorrowerAsync(user, db) : null;
            if (myBorrower is not null)
            {
                var myHold = (await HoldEndpoints.HoldsAsync(db, h => h.WorkId == id && h.BorrowerId == myBorrower.Id)).FirstOrDefault();
                var myDue = openLoans.Values.Where(l => l.BorrowerId == myBorrower.Id).Select(l => (DateTimeOffset?)l.DueAt).FirstOrDefault();
                mine = new MyWorkStatus(myHold, myDue, null);
            }
            if (user.UserId() is { } uid)
            {
                var reads = await db.ReadThroughs.AsNoTracking().Where(r => r.UserId == uid && r.WorkId == id)
                    .OrderByDescending(r => r.StartedAt ?? r.FinishedAt).ThenByDescending(r => r.Id)
                    .Select(r => new ReadThroughDto(r.Id, r.StartedAt, r.FinishedAt, r.Abandoned, r.Format, r.CurrentPage)).ToListAsync();
                var shelfRow = await db.UserBooks.AsNoTracking().Where(x => x.UserId == uid && x.WorkId == id)
                    .Select(x => new MyShelfDto(x.Status, x.Rating / 2.0, x.Review, x.IsPrivate, x.HasSpoilers, reads)).FirstOrDefaultAsync();
                mine = (mine ?? new MyWorkStatus(null, null, null)) with { Shelf = shelfRow };
            }

            // "Kimde" bilgisi kişisel veridir: sadece üye görme izni olanlara.
            var showBorrower = user.HasClaim(AuthClaims.Permission, Permissions.MembersRead);
            var now = clock.GetUtcNow();

            return Results.Ok(new WorkDetail(
                work.Id, work.Title, work.Subtitle,
                work.Authors.OrderBy(a => a.Position).Select(a => a.Author!.Name).ToList(),
                work.Category!.Name, work.Description, work.Language, work.FirstPublishedYear,
                work.RatingAvg, work.RatingCount,
                work.Editions.Select(e => new EditionDto(e.Id, e.Isbn13, e.Publisher, e.PublishedYear, e.PageCount, e.CoverPath != null,
                    e.Copies.OrderBy(c => c.Barcode).Select(c =>
                    {
                        openLoans.TryGetValue(c.Id, out var loan);
                        return new CopyDto(c.Id, c.Barcode, c.Location, c.Status, loan?.DueAt,
                            loan?.IsOverdue(now) ?? false, showBorrower ? loan?.Borrower?.DisplayName : null, c.Note);
                    }).ToList(),
                    e.Files.Select(f => new FileDto(f.Id, f.Format, f.SizeBytes)).ToList())).ToList(),
                work.CategoryId, holdsWaiting, mine,
                work.Series is null ? null : new SeriesRef(work.Series.Id, work.Series.Name, work.SeriesIndex),
                work.Tags.Select(t => new TagDto(t.TagId, t.Tag!.Name, 0)).OrderBy(t => t.Name).ToList(),
                work.Authors.OrderBy(a => a.Position).Select(a => new AuthorRef(a.AuthorId, a.Author!.Name, a.Role)).ToList()));
        });

        g.MapGet("/works/{id:int}/related", async (int id, ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            var work = await db.Works.AsNoTracking().Where(w => w.Id == id)
                .Select(w => new { w.SeriesId, Authors = w.Authors.Where(a => a.Role == AuthorRole.Author).Select(a => a.AuthorId).ToList() })
                .FirstOrDefaultAsync();
            if (work is null) return Results.NotFound();
            var series = work.SeriesId is null ? [] : await db.Works.AsNoTracking()
                .Where(w => w.SeriesId == work.SeriesId)
                .OrderBy(w => w.SeriesIndex == null).ThenBy(w => w.SeriesIndex).ThenBy(w => w.FirstPublishedYear)
                .Take(50).Select(ListItem).ToListAsync();
            var sameAuthor = await db.Works.AsNoTracking()
                .Where(w => w.Id != id && (work.SeriesId == null || w.SeriesId != work.SeriesId)
                            && w.Authors.Any(a => work.Authors.Contains(a.AuthorId)))
                .OrderByDescending(w => w.RatingCount).ThenBy(w => w.SearchText)
                .Take(12).Select(ListItem).ToListAsync();
            // Birlikte okunma: bu kitabı okuyan/okuyan kişilerin en çok okuduğu diğer kitaplar.
            var readers = db.UserBooks.Where(x => x.WorkId == id && x.Status != ReadingStatus.WantToRead).Select(x => x.UserId);
            var also = await db.UserBooks.AsNoTracking()
                .Where(x => x.WorkId != id && x.Status != ReadingStatus.WantToRead && readers.Contains(x.UserId))
                .GroupBy(x => x.WorkId)
                .Select(g => new { WorkId = g.Key, Count = g.Count(), Avg = g.Average(x => (double?)x.Rating) ?? 0 })
                .Where(x => x.Count >= 1)
                .OrderByDescending(x => x.Count).ThenByDescending(x => x.Avg)
                .Take(12).Select(x => x.WorkId).ToListAsync();
            var alsoItems = await db.Works.AsNoTracking().Where(w => also.Contains(w.Id)).Select(ListItem).ToListAsync();
            alsoItems = alsoItems.OrderBy(w => also.IndexOf(w.Id)).ToList();
            return Results.Ok(new RelatedWorks(series, sameAuthor, alsoItems));
        });

        g.MapGet("/tags", async (ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            var list = await db.Tags.AsNoTracking()
                .Select(t => new { t.Id, t.Name, Count = db.WorkTags.Count(x => x.TagId == t.Id) })
                .Where(t => t.Count > 0)
                .OrderByDescending(t => t.Count).ThenBy(t => t.Name)
                .ToListAsync();
            return Results.Ok(list.Select(t => new TagDto(t.Id, t.Name, t.Count)));
        });

        g.MapGet("/series", async (ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            var list = await db.Series.AsNoTracking()
                .Select(s => new { s.Id, s.Name, Count = db.Works.Count(w => w.SeriesId == s.Id) })
                .Where(s => s.Count > 0)
                .OrderBy(s => s.Name)
                .ToListAsync();
            return Results.Ok(list.Select(s => new SeriesDto(s.Id, s.Name, s.Count)));
        });

        g.MapGet("/authors/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            var author = await db.Authors.AsNoTracking().Where(a => a.Id == id).Select(a => new { a.Id, a.Name, a.Bio }).FirstOrDefaultAsync();
            if (author is null) return Results.NotFound();
            var works = await db.Works.AsNoTracking().Where(w => w.Authors.Any(a => a.AuthorId == id))
                .OrderBy(w => w.FirstPublishedYear == null).ThenBy(w => w.FirstPublishedYear).Select(ListItem).ToListAsync();
            return Results.Ok(new { author.Id, author.Name, author.Bio, Works = works });
        });

        g.MapPost("/works/bulk", async (BulkWorkUpdate body, CatalogService catalog, CancellationToken ct) =>
        {
            try { return Results.Ok(new { updated = await catalog.BulkUpdateAsync(body, ct) }); }
            catch (CatalogValidationException ex) { return Results.ValidationProblem(ex.Errors.ToDictionary(), title: "Bilgileri kontrol edin."); }
        }).RequireAuthorization(Permissions.CatalogWrite).Audited("catalog.work.bulk", details: a => string.Join(',',
            a.OfType<BulkWorkUpdate>().FirstOrDefault()?.WorkIds ?? []));

        // ISBN ile bilgi bul: önce bu kütüphanede var mı, sonra Open Library → Google Books.
        g.MapGet("/lookup/isbn/{isbn}", async (string isbn, KitapCellDbContext db, MetadataLookup lookup, CancellationToken ct) =>
        {
            var isbn13 = Isbn.Normalize(isbn);
            if (isbn13 is null) return Results.Problem(title: "ISBN geçersiz.", statusCode: 400);

            var existing = await db.Editions.AsNoTracking()
                .Where(e => e.Isbn13 == isbn13)
                .Select(e => new { e.WorkId, e.Work!.Title })
                .FirstOrDefaultAsync(ct);
            var meta = await lookup.LookupAsync(isbn13, ct);
            return Results.Ok(new IsbnLookupResult(isbn13, existing?.WorkId, existing?.Title, meta));
        }).RequireAuthorization(Permissions.CatalogWrite);

        g.MapPost("/works", async (NewBook body, CatalogService catalog, KitapCell.Application.Social.ActivityService activity, CancellationToken ct) =>
        {
            try
            {
                var result = await catalog.CreateAsync(body, ct);
                if (!result.AddedToExisting) await activity.NewWorkAsync(result.WorkId, ct);
                return Results.Created($"/api/v1/works/{result.WorkId}", result);
            }
            catch (CatalogValidationException ex)
            {
                return Results.ValidationProblem(ex.Errors.ToDictionary(), title: "Bilgileri kontrol edin.");
            }
        }).RequireAuthorization(Permissions.CatalogWrite)
            .Audited("catalog.work.create", details: a => a.OfType<KitapCell.Application.Catalog.NewBook>().FirstOrDefault()?.Title);

        g.MapGet("/editions/{id:int}/cover", async (int id, int? w, ClaimsPrincipal user, KitapCellDbContext db,
            SettingsStore settings, ICoverStore covers, HttpResponse response, CancellationToken ct) =>
        {
            // Katalog sayfasında 48 kapak var; her gezinmede 48 doğrulama isteği gitmesin. Kapak değişince en geç 1 saatte yenilenir
            // (kitap sayfası yüklemeden sonra ?v= ile hemen yeniler).
            response.Headers.CacheControl = "private, max-age=3600";
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            var path = await db.Editions.AsNoTracking().Where(e => e.Id == id).Select(e => e.CoverPath).FirstOrDefaultAsync();
            // ?w=320: listelerde küçük resim (asıl kapak yüzlerce KB olabiliyor).
            var full = w is > 0 ? await covers.ThumbnailAsync(id, path, w.Value, ct) : covers.Resolve(path);
            if (full is null) return Results.NotFound();
            var info = new FileInfo(full);
            var type = info.Extension switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
            return Results.File(full, type, lastModified: info.LastWriteTimeUtc,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{info.LastWriteTimeUtc.Ticks:x}-{info.Length:x}\""));
        });

        // Kapak yükleme. Çerez SameSite=Lax olduğu için başka siteden POST gelemez; bu yüzden
        // form antiforgery jetonu kapatıldı (API JSON tabanlı, sayfa formu yok).
        g.MapPost("/editions/{id:int}/cover", async (int id, IFormFile file, KitapCellDbContext db, ICoverStore covers,
            CancellationToken ct) =>
        {
            var edition = await db.Editions.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (edition is null) return Results.NotFound();
            if (file.Length > CoverStore.MaxBytes) return Results.Problem(title: "Kapak en fazla 5 MB olabilir.", statusCode: 413);
            try
            {
                await using var stream = file.OpenReadStream();
                edition.CoverPath = await covers.SaveAsync(id, stream, file.ContentType, ct);
                await db.SaveChangesAsync(ct);
                return Results.NoContent();
            }
            catch (InvalidDataException ex)
            {
                return Results.Problem(title: ex.Message, statusCode: 400);
            }
        }).RequireAuthorization(Permissions.CatalogWrite).DisableAntiforgery()
            .Audited("catalog.cover.upload");

        g.MapGet("/categories", async (ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CanReadCatalog(user, settings)) return Results.Unauthorized();
            var list = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder)
                .Select(c => new CategoryDto(c.Id, c.Name, c.Icon, db.Works.Count(w => w.CategoryId == c.Id)))
                .ToListAsync();
            return Results.Ok(list);
        });
    }

    /// <summary>Katalog listesindeki satır; liste, seri, yazar ve öneri şeritlerinde aynı biçim.</summary>
    internal static readonly System.Linq.Expressions.Expression<Func<Work, WorkListItem>> ListItem = w => new WorkListItem(
        w.Id, w.Title,
        Work.SplitAuthors(w.AuthorNames),
        w.Category!.Name, w.FirstPublishedYear,
        w.Editions.SelectMany(e => e.Copies).Count(c => c.Status != CopyStatus.Withdrawn),
        w.Editions.SelectMany(e => e.Copies).Count(c => c.Status == CopyStatus.Available),
        w.Editions.Any(e => e.Files.Any()),
        w.RatingAvg,
        w.Editions.Where(e => e.CoverPath != null).Select(e => (int?)e.Id).FirstOrDefault(),
        w.Series != null ? w.Series.Name : null, w.SeriesIndex);

    internal static async Task<bool> CanReadCatalog(ClaimsPrincipal user, SettingsStore settings) =>
        user.HasClaim(AuthClaims.Permission, Permissions.CatalogRead)
        || await settings.GetAsync(GuestAccessKey, GuestAccess.None) >= GuestAccess.Catalog;
}
