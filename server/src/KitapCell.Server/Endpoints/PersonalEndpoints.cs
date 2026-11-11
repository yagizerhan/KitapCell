using System.Globalization;
using System.Security.Claims;
using System.Text;
using KitapCell.Application.Reading;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record BookListDto(int Id, string Name, string? Description, bool IsPublic, int Count, string Owner, bool IsMine,
    IReadOnlyList<int> CoverEditionIds, DateTimeOffset UpdatedAt);

public sealed record BookListDetail(int Id, string Name, string? Description, bool IsPublic, string Owner, bool IsMine,
    IReadOnlyList<WorkListItem> Works);

public sealed record BookListInput(string Name, string? Description, bool IsPublic);

public sealed record ListItemInput(int WorkId);

public sealed record ListOrderInput(IReadOnlyList<int> WorkIds);

public sealed record ImportRequest(IReadOnlyList<ImportRow> Rows, bool CreateMissing);

public sealed record AnnotationDto(int Id, int FileId, AnnotationKind Kind, string Locator, string? Text, string? Note, string? Color,
    double Percent, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record AnnotationInput(AnnotationKind Kind, string Locator, string? Text, string? Note, string? Color, double Percent);

public sealed record AnnotationPatch(string? Note, string? Color);

public sealed record MyAnnotationGroup(int WorkId, string Title, IReadOnlyList<string> Authors, int? CoverEditionId,
    IReadOnlyList<AnnotationDto> Items);

public sealed record CountItem(string Name, int Count, int? Id = null);

public sealed record MonthStat(int Month, int Books, int Pages);

public sealed record BookStat(int WorkId, string Title, int? Pages, int? CoverEditionId);

public sealed record ReadingStats(
    int? Year, IReadOnlyList<int> Years, int Books, int Pages, double? AvgRating, int Rereads, int Abandoned,
    double? AvgDaysToFinish, IReadOnlyList<MonthStat> Months, IReadOnlyList<CountItem> Categories,
    IReadOnlyList<CountItem> Authors, IReadOnlyList<CountItem> Ratings, IReadOnlyList<CountItem> Formats,
    IReadOnlyList<CountItem> Languages, BookStat? Longest, BookStat? Shortest, int Annotations,
    int ReadingMinutes, int StreakDays, int LongestStreak, IReadOnlyList<DayStat> Days);

public sealed record DayStat(string Date, int Minutes);

/// <summary>
/// Kişisel okuma tarafı: okumalar (yeniden okuma, elle tarih), listeler, istatistik, içe/dışa aktarma, okuyucu notları.
/// </summary>
public static class PersonalEndpoints
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static void MapPersonalEndpoints(this RouteGroupBuilder api)
    {
        var me = api.MapGroup("/me").WithTags("Kitaplığım").RequireAuthorization();

        // ── Okumalar ─────────────────────────────────────────────────────────
        me.MapPost("/books/{workId:int}/reread", async (int workId, ClaimsPrincipal user, ShelfService shelf) =>
            await Shelf(async () => Results.Ok(Dto(await shelf.StartRereadAsync(user.UserId()!.Value, workId)))));

        me.MapPost("/books/{workId:int}/reads", async (int workId, ReadThroughInput body, ClaimsPrincipal user, ShelfService shelf) =>
            await Shelf(async () => Results.Ok(Dto(await shelf.AddReadAsync(user.UserId()!.Value, workId, body)))));

        me.MapPut("/reads/{id:int}", async (int id, ReadThroughInput body, ClaimsPrincipal user, ShelfService shelf) =>
            await Shelf(async () => Results.Ok(Dto(await shelf.UpdateReadAsync(user.UserId()!.Value, id, body)))));

        me.MapDelete("/reads/{id:int}", async (int id, ClaimsPrincipal user, ShelfService shelf) =>
            await Shelf(async () => { await shelf.DeleteReadAsync(user.UserId()!.Value, id); return Results.NoContent(); }));

        // ── Listeler ─────────────────────────────────────────────────────────
        me.MapGet("/lists", async (int? containing, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var uid = user.UserId()!.Value;
            var lists = await ListsAsync(db, uid, l => l.UserId == uid);
            if (containing is null) return Results.Ok(lists);
            var having = await db.BookListItems.Where(i => i.WorkId == containing && i.BookList!.UserId == uid)
                .Select(i => i.BookListId).ToListAsync();
            return Results.Ok(lists.Select(l => new { l.Id, l.Name, l.IsPublic, l.Count, Contains = having.Contains(l.Id) }));
        });

        me.MapPost("/lists", async (BookListInput body, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock,
            KitapCell.Application.Social.ActivityService activity) =>
        {
            if (Invalid(body) is { } problem) return problem;
            var now = clock.GetUtcNow();
            var list = new BookList
            {
                UserId = user.UserId()!.Value, Name = body.Name.Trim(), Description = Clean(body.Description),
                IsPublic = body.IsPublic, CreatedAt = now, UpdatedAt = now
            };
            db.BookLists.Add(list);
            await db.SaveChangesAsync();
            if (list.IsPublic) await activity.RecordAsync(list.UserId, ActivityKind.ListShared, listId: list.Id);
            return Results.Ok(new { list.Id });
        });

        me.MapPut("/lists/{id:int}", async (int id, BookListInput body, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock,
            KitapCell.Application.Social.ActivityService activity) =>
        {
            if (Invalid(body) is { } problem) return problem;
            var list = await db.BookLists.FirstOrDefaultAsync(l => l.Id == id && l.UserId == user.UserId());
            if (list is null) return Results.NotFound();
            list.Name = body.Name.Trim();
            list.Description = Clean(body.Description);
            var becamePublic = body.IsPublic && !list.IsPublic;
            list.IsPublic = body.IsPublic;
            list.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            if (becamePublic) await activity.RecordAsync(list.UserId, ActivityKind.ListShared, listId: list.Id);
            return Results.NoContent();
        });

        me.MapDelete("/lists/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var list = await db.BookLists.FirstOrDefaultAsync(l => l.Id == id && l.UserId == user.UserId());
            if (list is null) return Results.NotFound();
            db.BookLists.Remove(list);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        me.MapPost("/lists/{id:int}/items", async (int id, ListItemInput body, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            var list = await db.BookLists.FirstOrDefaultAsync(l => l.Id == id && l.UserId == user.UserId());
            if (list is null || !await db.Works.AnyAsync(w => w.Id == body.WorkId)) return Results.NotFound();
            if (await db.BookListItems.AnyAsync(i => i.BookListId == id && i.WorkId == body.WorkId)) return Results.NoContent();
            if (await db.BookListItems.CountAsync(i => i.BookListId == id) >= 1000)
                return Results.Problem(title: "Bir listede en fazla 1000 kitap olabilir.", statusCode: 400);
            var pos = await db.BookListItems.Where(i => i.BookListId == id).Select(i => (int?)i.Position).MaxAsync() ?? 0;
            var now = clock.GetUtcNow();
            db.BookListItems.Add(new BookListItem { BookListId = id, WorkId = body.WorkId, Position = pos + 1, AddedAt = now });
            list.UpdatedAt = now;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        me.MapDelete("/lists/{id:int}/items/{workId:int}", async (int id, int workId, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var item = await db.BookListItems.FirstOrDefaultAsync(i => i.BookListId == id && i.WorkId == workId && i.BookList!.UserId == user.UserId());
            if (item is null) return Results.NotFound();
            db.BookListItems.Remove(item);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        me.MapPut("/lists/{id:int}/order", async (int id, ListOrderInput body, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var items = await db.BookListItems.Where(i => i.BookListId == id && i.BookList!.UserId == user.UserId()).ToListAsync();
            if (items.Count == 0) return Results.NotFound();
            for (var i = 0; i < body.WorkIds.Count; i++)
                if (items.FirstOrDefault(x => x.WorkId == body.WorkIds[i]) is { } item) item.Position = i + 1;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Herkese açık listeler (okuma listeleri) ve tek liste. Katalog okuma izni olan herkes görür.
        api.MapGet("/lists", async (ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CatalogEndpoints.CanReadCatalog(user, settings)) return Results.Unauthorized();
            return Results.Ok(await ListsAsync(db, user.UserId(), l => l.IsPublic && l.Items.Any()));
        }).WithTags("Kitaplığım");

        api.MapGet("/lists/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            var uid = user.UserId();
            var list = await db.BookLists.AsNoTracking().Where(l => l.Id == id)
                .Select(l => new { l.Id, l.Name, l.Description, l.IsPublic, l.UserId, Owner = l.User!.DisplayName }).FirstOrDefaultAsync();
            if (list is null || (!list.IsPublic && list.UserId != uid)) return Results.NotFound();
            if (list.UserId != uid && !await CatalogEndpoints.CanReadCatalog(user, settings)) return Results.Unauthorized();
            var order = await db.BookListItems.AsNoTracking().Where(i => i.BookListId == id).OrderBy(i => i.Position)
                .Select(i => i.WorkId).ToListAsync();
            var works = await db.Works.AsNoTracking().Where(w => order.Contains(w.Id)).Select(CatalogEndpoints.ListItem).ToListAsync();
            works = works.OrderBy(w => order.IndexOf(w.Id)).ToList();
            var owner = uid is null ? LibraryEndpoints.ShortName(list.Owner) : list.Owner;
            return Results.Ok(new BookListDetail(list.Id, list.Name, list.Description, list.IsPublic, owner, list.UserId == uid, works));
        }).WithTags("Kitaplığım");

        // ── İstatistik ───────────────────────────────────────────────────────
        me.MapGet("/stats", async (int? year, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
            Results.Ok(await StatsAsync(db, user.UserId()!.Value, year, clock)));

        // ── İçe / dışa aktarma ───────────────────────────────────────────────
        me.MapPost("/import", async (ImportRequest body, ClaimsPrincipal user, LibraryImportService import, SettingsStore settings) =>
        {
            // Kurumda üyeler kataloğa kitap ekleyemez; sadece katalog izni olan (ya da kişisel profil) eksikleri ekler.
            var personal = await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution) == LibraryProfile.Personal;
            var canCreate = body.CreateMissing && (personal || user.HasClaim(AuthClaims.Permission, Permissions.CatalogWrite));
            try { return Results.Ok(await import.ImportAsync(user.UserId()!.Value, body.Rows, canCreate)); }
            catch (ShelfException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
        }).Audited("library.import", details: a => $"{a.OfType<ImportRequest>().FirstOrDefault()?.Rows.Count} satır");

        // Goodreads biçimi: StoryGraph, Hardcover ve BookWyrm bunu içe alabiliyor.
        me.MapGet("/export.csv", async (ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var uid = user.UserId()!.Value;
            var rows = await db.UserBooks.AsNoTracking().Where(x => x.UserId == uid)
                .Select(x => new
                {
                    x.WorkId, x.Work!.Title, x.Status, x.Rating, x.Review, x.StartedAt, x.FinishedAt, x.UpdatedAt,
                    Authors = Work.SplitAuthors(x.Work.AuthorNames),
                    Isbn = x.Work.Editions.Where(e => e.Isbn13 != null).Select(e => e.Isbn13).FirstOrDefault(),
                    Publisher = x.Work.Editions.Select(e => e.Publisher).FirstOrDefault(),
                    Pages = x.Work.Editions.Max(e => e.PageCount),
                    x.Work.FirstPublishedYear,
                    Reads = db.ReadThroughs.Count(r => r.UserId == uid && r.WorkId == x.WorkId && r.FinishedAt != null && !r.Abandoned),
                    Lists = db.BookListItems.Where(i => i.WorkId == x.WorkId && i.BookList!.UserId == uid).Select(i => i.BookList!.Name).ToList()
                }).ToListAsync();
            var sb = new StringBuilder();
            sb.AppendLine("Book Id,Title,Author,Additional Authors,ISBN,ISBN13,My Rating,Publisher,Number of Pages,Original Publication Year,Date Read,Date Added,Bookshelves,Exclusive Shelf,My Review,Read Count");
            foreach (var r in rows)
            {
                var shelfName = r.Status switch
                {
                    ReadingStatus.Read => "read", ReadingStatus.Reading => "currently-reading",
                    ReadingStatus.Abandoned => "did-not-finish", _ => "to-read"
                };
                sb.AppendLine(string.Join(',', new[]
                {
                    r.WorkId.ToString(CultureInfo.InvariantCulture), Csv(r.Title), Csv(r.Authors.FirstOrDefault()),
                    Csv(string.Join(", ", r.Authors.Skip(1))), "", Csv(r.Isbn),
                    // Goodreads tam yıldız kullanır; yarım yıldız yukarı yuvarlanır.
                    r.Rating is { } h ? ((h + 1) / 2).ToString(CultureInfo.InvariantCulture) : "0",
                    Csv(r.Publisher), r.Pages?.ToString(CultureInfo.InvariantCulture) ?? "",
                    r.FirstPublishedYear?.ToString(CultureInfo.InvariantCulture) ?? "",
                    r.FinishedAt?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "",
                    (r.StartedAt ?? r.UpdatedAt).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture),
                    Csv(string.Join(", ", r.Lists.Prepend(shelfName))), shelfName, Csv(r.Review),
                    r.Reads.ToString(CultureInfo.InvariantCulture)
                }));
            }
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(),
                "text/csv; charset=utf-8", "kitapcell-kitapligim.csv");
        });

        // Kişisel verilerin tamamı (KVKK: veri sahibinin erişim hakkı). Şifre özeti ve güvenlik damgası gibi
        // hesap güvenliği alanları dışında kişi hakkında tutulan her şey.
        me.MapGet("/data.json", async (ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            var uid = user.UserId()!.Value;
            var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == uid);
            var borrowerIds = await db.Borrowers.Where(b => b.UserId == uid).Select(b => b.Id).ToListAsync();
            var data = new
            {
                exportedAt = clock.GetUtcNow(),
                account = new { u.Id, u.DisplayName, u.Email, u.MemberNo, u.ClassName, u.Role, u.Status, u.CreatedAt, u.LastLoginAt,
                    u.ShareActivity, mutedNotifications = u.MutedNotifications, koreaderSync = u.KosyncKeyHash != null },
                books = await db.UserBooks.AsNoTracking().Where(x => x.UserId == uid)
                    .Select(x => new { x.WorkId, x.Work!.Title, x.Status, rating = x.Rating / 2.0, x.Review, x.IsPrivate, x.HasSpoilers, x.StartedAt, x.FinishedAt, x.UpdatedAt }).ToListAsync(),
                reads = await db.ReadThroughs.AsNoTracking().Where(x => x.UserId == uid)
                    .Select(x => new { x.WorkId, x.StartedAt, x.FinishedAt, x.Abandoned, x.Format, x.CurrentPage }).ToListAsync(),
                goals = await db.ReadingGoals.AsNoTracking().Where(x => x.UserId == uid).Select(x => new { x.Year, x.Target }).ToListAsync(),
                lists = await db.BookLists.AsNoTracking().Where(x => x.UserId == uid)
                    .Select(l => new { l.Name, l.Description, l.IsPublic, l.CreatedAt, works = l.Items.OrderBy(i => i.Position).Select(i => i.Work!.Title).ToList() }).ToListAsync(),
                annotations = await db.Annotations.AsNoTracking().Where(x => x.UserId == uid)
                    .Select(a => new { book = a.DigitalFile!.Edition!.Work!.Title, a.Kind, a.Text, a.Note, a.Color, a.Percent, a.CreatedAt }).ToListAsync(),
                readingProgress = await db.ReadingProgress.AsNoTracking().Where(x => x.UserId == uid)
                    .Select(p => new { book = p.DigitalFile!.Edition!.Work!.Title, p.Percent, p.DeviceLabel, p.StartedAt, p.UpdatedAt, p.FinishedAt }).ToListAsync(),
                readingDays = await db.ReadingDays.AsNoTracking().Where(x => x.UserId == uid).Select(d => new { d.Day, minutes = d.Seconds / 60 }).ToListAsync(),
                activity = await db.Activities.AsNoTracking().Where(x => x.UserId == uid)
                    .Select(a => new { a.Kind, book = a.Work != null ? a.Work.Title : null, a.Excerpt, a.CreatedAt }).ToListAsync(),
                comments = await db.ActivityComments.AsNoTracking().Where(x => x.UserId == uid).Select(c => new { c.Text, c.CreatedAt }).ToListAsync(),
                following = await db.Follows.AsNoTracking().Where(f => f.FollowerId == uid)
                    .Join(db.Users, f => f.FolloweeId, x => x.Id, (f, x) => new { x.DisplayName, f.CreatedAt }).ToListAsync(),
                notifications = await db.Notifications.AsNoTracking().Where(n => n.UserId == uid)
                    .OrderByDescending(n => n.Id).Select(n => new { n.Type, n.Text, n.CreatedAt, n.ReadAt }).ToListAsync(),
                loans = await db.Loans.AsNoTracking().Where(l => borrowerIds.Contains(l.BorrowerId))
                    .Select(l => new { l.Copy!.Edition!.Work!.Title, l.Copy.Barcode, l.LoanedAt, l.DueAt, l.ReturnedAt, l.RenewCount }).ToListAsync(),
                holds = await db.Holds.AsNoTracking().Where(h => borrowerIds.Contains(h.BorrowerId))
                    .Select(h => new { h.Work!.Title, h.CreatedAt, h.ReadyAt, h.CancelledAt, h.CancelReason }).ToListAsync(),
                fines = await db.Fines.AsNoTracking().Where(f => borrowerIds.Contains(f.Loan!.BorrowerId))
                    .Select(f => new { f.Amount, f.Reason, f.CreatedAt, f.PaidAt, f.WaivedAt }).ToListAsync(),
            };
            var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(data, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
            {
                WriteIndented = true,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase) }
            });
            return Results.File(json, "application/json; charset=utf-8", "kitapcell-verilerim.json");
        }).Audited("me.data.export");

        // ── Okuyucu notları ──────────────────────────────────────────────────
        api.MapGet("/files/{id:int}/annotations", async (int id, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var uid = user.UserId()!.Value;
            var rows = await db.Annotations.AsNoTracking().Where(a => a.UserId == uid && a.DigitalFileId == id)
                .OrderBy(a => a.Percent).ThenBy(a => a.CreatedAt).ToListAsync();
            return Results.Ok(rows.Select(Dto));
        }).RequireAuthorization().WithTags("Okuma");

        api.MapPost("/files/{id:int}/annotations", async (int id, AnnotationInput body, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            if (string.IsNullOrWhiteSpace(body.Locator) || body.Locator.Length > 2000 || body.Percent is < 0 or > 1
                || body.Text?.Length > 4000 || body.Note?.Length > 4000 || (body.Color is not null && !Colors.Contains(body.Color)))
                return Results.Problem(title: "Geçersiz not.", statusCode: 400);
            if (!await db.DigitalFiles.AnyAsync(f => f.Id == id)) return Results.NotFound();
            var uid = user.UserId()!.Value;
            if (await db.Annotations.CountAsync(a => a.UserId == uid && a.DigitalFileId == id) >= 5000)
                return Results.Problem(title: "Bu kitapta çok fazla not var.", statusCode: 400);
            var now = clock.GetUtcNow();
            var row = new Annotation
            {
                UserId = uid, DigitalFileId = id, Kind = body.Kind, Locator = body.Locator, Text = Clean(body.Text),
                Note = Clean(body.Note), Color = body.Kind == AnnotationKind.Highlight ? body.Color ?? "yellow" : body.Color,
                Percent = body.Percent, CreatedAt = now, UpdatedAt = now
            };
            db.Annotations.Add(row);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(row));
        }).RequireAuthorization().WithTags("Okuma");

        api.MapPatch("/annotations/{id:int}", async (int id, AnnotationPatch body, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            if (body.Note?.Length > 4000 || (body.Color is not null && !Colors.Contains(body.Color)))
                return Results.Problem(title: "Geçersiz not.", statusCode: 400);
            var row = await db.Annotations.FirstOrDefaultAsync(a => a.Id == id && a.UserId == user.UserId());
            if (row is null) return Results.NotFound();
            row.Note = Clean(body.Note);
            if (body.Color is not null) row.Color = body.Color;
            row.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.Ok(Dto(row));
        }).RequireAuthorization().WithTags("Okuma");

        api.MapDelete("/annotations/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var row = await db.Annotations.FirstOrDefaultAsync(a => a.Id == id && a.UserId == user.UserId());
            if (row is null) return Results.NotFound();
            db.Annotations.Remove(row);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization().WithTags("Okuma");

        // Bütün notlarım, kitap kitap. ?format=md ile Markdown dosyası.
        me.MapGet("/annotations", async (string? format, int? workId, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var uid = user.UserId()!.Value;
            var q = db.Annotations.AsNoTracking().Where(a => a.UserId == uid && a.Kind != AnnotationKind.Bookmark);
            if (workId is not null) q = q.Where(a => a.DigitalFile!.Edition!.WorkId == workId);
            var rows = await q.Select(a => new
            {
                a.Id, a.DigitalFileId, a.Kind, a.Locator, a.Text, a.Note, a.Color, a.Percent, a.CreatedAt, a.UpdatedAt,
                a.DigitalFile!.Edition!.WorkId, a.DigitalFile.Edition.Work!.Title,
                Authors = Work.SplitAuthors(a.DigitalFile.Edition.Work.AuthorNames),
                Cover = a.DigitalFile.Edition.CoverPath != null ? (int?)a.DigitalFile.EditionId : null
            }).ToListAsync();
            var groups = rows.GroupBy(r => r.WorkId).Select(g => new MyAnnotationGroup(g.Key, g.First().Title, g.First().Authors, g.First().Cover,
                g.OrderBy(r => r.Percent).Select(r => new AnnotationDto(r.Id, r.DigitalFileId, r.Kind, r.Locator, r.Text, r.Note, r.Color,
                    r.Percent, r.CreatedAt, r.UpdatedAt)).ToList()))
                .OrderByDescending(g => g.Items.Max(i => i.UpdatedAt)).ToList();
            if (format != "md") return Results.Ok(groups);
            var sb = new StringBuilder();
            foreach (var g in groups)
            {
                sb.Append("# ").AppendLine(g.Title);
                if (g.Authors.Count > 0) sb.Append("*").Append(string.Join(", ", g.Authors)).AppendLine("*");
                sb.AppendLine();
                foreach (var a in g.Items)
                {
                    if (a.Text is not null) sb.Append("> ").AppendLine(a.Text.ReplaceLineEndings("\n> "));
                    if (a.Note is not null) sb.AppendLine().AppendLine(a.Note);
                    sb.Append("— %").AppendLine(Math.Round(a.Percent * 100).ToString(Tr)).AppendLine();
                }
            }
            return Results.File(Encoding.UTF8.GetBytes(sb.ToString()), "text/markdown; charset=utf-8", "kitapcell-notlarim.md");
        });
    }

    private static readonly HashSet<string> Colors = ["yellow", "green", "blue", "pink", "purple"];

    private static AnnotationDto Dto(Annotation a) =>
        new(a.Id, a.DigitalFileId, a.Kind, a.Locator, a.Text, a.Note, a.Color, a.Percent, a.CreatedAt, a.UpdatedAt);

    private static ReadThroughDto Dto(ReadThrough r) => new(r.Id, r.StartedAt, r.FinishedAt, r.Abandoned, r.Format, r.CurrentPage);

    private static async Task<IResult> Shelf(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ShelfException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
        catch (KeyNotFoundException) { return Results.NotFound(); }
    }

    private static IResult? Invalid(BookListInput body) =>
        string.IsNullOrWhiteSpace(body.Name) || body.Name.Trim().Length > 120 || body.Description?.Length > 2000
            ? Results.Problem(title: "Liste adı 1–120 karakter olmalı.", statusCode: 400) : null;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string Csv(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        // Hesap tablosu formül enjeksiyonu: =, +, -, @ ile başlayan hücreler metin olarak kalsın.
        if (s[0] is '=' or '+' or '-' or '@') s = "'" + s;
        return s.Contains(',') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    /// <summary>Bir okurun listeleri: kendisiyse hepsi, değilse herkese açık olanlar.</summary>
    internal static Task<List<BookListDto>> ListsForAsync(KitapCellDbContext db, int me, int owner) =>
        ListsAsync(db, me, l => l.UserId == owner && (l.IsPublic || owner == me));

    private static async Task<List<BookListDto>> ListsAsync(KitapCellDbContext db, int? me,
        System.Linq.Expressions.Expression<Func<BookList, bool>> filter)
    {
        var rows = await db.BookLists.AsNoTracking().Where(filter)
            .OrderByDescending(l => l.UpdatedAt)
            .Select(l => new
            {
                l.Id, l.Name, l.Description, l.IsPublic, Count = l.Items.Count, Owner = l.User!.DisplayName, l.UserId, l.UpdatedAt,
                Covers = l.Items.OrderBy(i => i.Position)
                    .Select(i => i.Work!.Editions.Where(e => e.CoverPath != null).Select(e => (int?)e.Id).FirstOrDefault())
                    .Where(c => c != null).Take(4).ToList()
            }).ToListAsync();
        return rows.Select(l => new BookListDto(l.Id, l.Name, l.Description, l.IsPublic, l.Count,
            me is null ? LibraryEndpoints.ShortName(l.Owner) : l.Owner, l.UserId == me,
            l.Covers.Select(c => c!.Value).ToList(), l.UpdatedAt)).ToList();
    }

    internal static async Task<ReadingStats> StatsAsync(KitapCellDbContext db, int userId, int? year, TimeProvider clock)
    {
        var zone = clock.LocalTimeZone;
        var reads = await db.ReadThroughs.AsNoTracking().Where(r => r.UserId == userId)
            .Select(r => new
            {
                r.WorkId, r.StartedAt, r.FinishedAt, r.Abandoned, r.Format, r.Work!.Title, Category = r.Work.Category!.Name,
                r.Work.Language, Pages = r.Work.Editions.Max(e => e.PageCount),
                Cover = r.Work.Editions.Where(e => e.CoverPath != null).Select(e => (int?)e.Id).FirstOrDefault()
            }).ToListAsync();
        // Yazarlar ayrı ve düz bir sorguyla (iç içe koleksiyon, bütün yazar tablosunu kuran alt sorguya dönüşüyordu).
        var readWorkIds = reads.Select(r => r.WorkId).Distinct().ToList();
        var authorsByWork = (await db.WorkAuthors.AsNoTracking()
                .Where(a => readWorkIds.Contains(a.WorkId) && a.Role == AuthorRole.Author)
                .Select(a => new { a.WorkId, a.AuthorId, a.Author!.Name }).ToListAsync())
            .GroupBy(a => a.WorkId).ToDictionary(g => g.Key, g => g.Select(a => new { a.AuthorId, a.Name }).ToList());
        int? Year(DateTimeOffset? d) => d is null ? null : TimeZoneInfo.ConvertTime(d.Value, zone).Year;
        var years = reads.Select(r => Year(r.FinishedAt)).Where(y => y is not null).Select(y => y!.Value).Distinct().OrderDescending().ToList();
        var finished = reads.Where(r => r.FinishedAt is not null && !r.Abandoned && (year is null || Year(r.FinishedAt) == year)).ToList();
        var abandoned = reads.Count(r => r.Abandoned && (year is null || Year(r.FinishedAt) == year));
        var firstReads = new HashSet<int>();
        var rereads = 0;
        foreach (var r in reads.Where(r => r.FinishedAt is not null && !r.Abandoned).OrderBy(r => r.FinishedAt))
            if (!firstReads.Add(r.WorkId) && (year is null || Year(r.FinishedAt) == year)) rereads++;

        var workIds = finished.Select(r => r.WorkId).Distinct().ToList();
        var ratings = await db.UserBooks.AsNoTracking().Where(x => x.UserId == userId && x.Rating != null && workIds.Contains(x.WorkId))
            .Select(x => x.Rating!.Value).ToListAsync();
        var months = Enumerable.Range(1, 12).Select(m =>
        {
            var inMonth = finished.Where(r => TimeZoneInfo.ConvertTime(r.FinishedAt!.Value, zone).Month == m).ToList();
            return new MonthStat(m, inMonth.Count, inMonth.Sum(r => r.Pages ?? 0));
        }).ToList();
        var withPages = finished.Where(r => r.Pages is > 0).ToList();
        var durations = finished.Where(r => r.StartedAt is not null && r.FinishedAt >= r.StartedAt)
            .Select(r => (r.FinishedAt!.Value - r.StartedAt!.Value).TotalDays).ToList();
        var annotations = await db.Annotations.CountAsync(a => a.UserId == userId);

        // Okuma süresi ve seri: ReadingDays tablosundan.
        var days = await db.ReadingDays.AsNoTracking().Where(d => d.UserId == userId).OrderBy(d => d.Day).ToListAsync();
        var dayMinutes = days.Where(d => year is null || d.Day / 10000 == year).ToList();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var set = days.Where(d => d.Seconds >= 60).Select(d => d.Day).ToHashSet();
        static int Key(DateOnly d) => d.Year * 10000 + d.Month * 100 + d.Day;
        var streak = 0;
        var cursor = set.Contains(Key(today)) ? today : today.AddDays(-1);
        while (set.Contains(Key(cursor))) { streak++; cursor = cursor.AddDays(-1); }
        int longest = 0, run = 0;
        DateOnly? prev = null;
        foreach (var d in set.Order().Select(k => new DateOnly(k / 10000, k / 100 % 100, k % 100)))
        {
            run = prev is { } p && p.AddDays(1) == d ? run + 1 : 1;
            longest = Math.Max(longest, run);
            prev = d;
        }
        var recent = Enumerable.Range(0, 365).Select(i => today.AddDays(-364 + i))
            .Select(d => new DayStat(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                (int)((days.FirstOrDefault(x => x.Day == Key(d))?.Seconds ?? 0) / 60))).ToList();

        return new ReadingStats(
            year, years, finished.Count, finished.Sum(r => r.Pages ?? 0),
            ratings.Count == 0 ? null : Math.Round(ratings.Average() / 2.0, 2), rereads, abandoned,
            durations.Count == 0 ? null : Math.Round(durations.Average(), 1), months,
            finished.GroupBy(r => r.Category).Select(g => new CountItem(g.Key, g.Count())).OrderByDescending(c => c.Count).Take(12).ToList(),
            finished.SelectMany(r => authorsByWork.GetValueOrDefault(r.WorkId) ?? []).GroupBy(a => a.AuthorId)
                .Select(g => new CountItem(g.First().Name, g.Count(), g.Key)).OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.Create(Tr, false)).Take(10).ToList(),
            Enumerable.Range(1, 10).Reverse().Select(h => new CountItem((h / 2.0).ToString("0.#", Tr), ratings.Count(r => r == h))).ToList(),
            finished.GroupBy(r => r.Format).Select(g => new CountItem(g.Key switch
            {
                ReadFormat.Ebook => "E-kitap", ReadFormat.Audio => "Sesli kitap", _ => "Basılı"
            }, g.Count())).ToList(),
            finished.GroupBy(r => r.Language).Select(g => new CountItem(g.Key, g.Count())).OrderByDescending(c => c.Count).ToList(),
            withPages.MaxBy(r => r.Pages) is { } l ? new BookStat(l.WorkId, l.Title, l.Pages, l.Cover) : null,
            withPages.MinBy(r => r.Pages) is { } s ? new BookStat(s.WorkId, s.Title, s.Pages, s.Cover) : null,
            annotations,
            (int)(dayMinutes.Sum(d => d.Seconds) / 60), streak, longest, recent);
    }
}
