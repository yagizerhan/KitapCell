using System.Security.Claims;
using KitapCell.Application.Reading;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record MyBookDto(int WorkId, string Title, IReadOnlyList<string> Authors, int? CoverEditionId, ReadingStatus Status,
    double? Rating, string? Review, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, DateTimeOffset UpdatedAt, int? PageCount, int? CurrentPage);

public sealed record GoalDto(int Year, int? Target, int Read);

public sealed record GoalInput(int Year, int Target);

public sealed record ReviewDto(int UserId, string UserName, double? Rating, string? Review, DateTimeOffset UpdatedAt, bool HasSpoilers, bool IsMine);

public sealed record BorrowerRow(int Id, string DisplayName, string? Phone, string? MemberNo, bool IsMember, int ActiveLoans);

public sealed record NewBorrower(string DisplayName, string? Phone, string? Note);

public sealed record OpenLoanRow(int LoanId, string Barcode, int WorkId, string Title, int BorrowerId, string Borrower,
    string? Phone, DateTimeOffset LoanedAt, DateTimeOffset DueAt, bool Overdue);

/// <summary>Kişisel kitaplık (okuma durumu, puan, hedef), yorumlar ve hesabı olmayanlara ödünç ("kime verdim").</summary>
public static class LibraryEndpoints
{
    /// <summary>"Ayşe Kaya" → "Ayşe K."</summary>
    internal static string ShortName(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? (parts.FirstOrDefault() ?? "Bir okur") : $"{parts[0]} {char.ToUpper(parts[^1][0], new System.Globalization.CultureInfo("tr-TR"))}.";
    }

    public static void MapLibraryEndpoints(this RouteGroupBuilder api)
    {
        var me = api.MapGroup("/me").WithTags("Kitaplığım").RequireAuthorization();

        me.MapGet("/books", async (ReadingStatus? status, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var userId = user.UserId()!.Value;
            var q = db.UserBooks.AsNoTracking().Where(x => x.UserId == userId);
            if (status is not null) q = q.Where(x => x.Status == status);
            var rows = await q.OrderByDescending(x => x.UpdatedAt)
                .Select(x => new MyBookDto(x.WorkId, x.Work!.Title,
                    Work.SplitAuthors(x.Work.AuthorNames),
                    x.Work.Editions.Where(e => e.CoverPath != null).Select(e => (int?)e.Id).FirstOrDefault(),
                    x.Status, x.Rating / 2.0, x.Review, x.StartedAt, x.FinishedAt, x.UpdatedAt,
                    x.Work.Editions.Max(e => e.PageCount),
                    db.ReadThroughs.Where(r => r.UserId == userId && r.WorkId == x.WorkId && r.FinishedAt == null && !r.Abandoned)
                        .OrderByDescending(r => r.Id).Select(r => r.CurrentPage).FirstOrDefault()))
                .ToListAsync();
            return Results.Ok(rows);
        });

        me.MapPut("/books/{workId:int}", async (int workId, ShelfInput body, ClaimsPrincipal user, ShelfService shelf) =>
        {
            try
            {
                var row = await shelf.SetAsync(user.UserId()!.Value, workId, body);
                return Results.Ok(new { row.Status, Rating = ShelfService.ToStars(row.Rating), row.StartedAt, row.FinishedAt });
            }
            catch (ShelfException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        me.MapDelete("/books/{workId:int}", async (int workId, ClaimsPrincipal user, ShelfService shelf) =>
        {
            await shelf.RemoveAsync(user.UserId()!.Value, workId);
            return Results.NoContent();
        });

        me.MapGet("/goal", async (int? year, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            var userId = user.UserId()!.Value;
            var y = year ?? TimeZoneInfo.ConvertTime(clock.GetUtcNow(), clock.LocalTimeZone).Year;
            var target = await db.ReadingGoals.AsNoTracking().Where(g => g.UserId == userId && g.Year == y)
                .Select(g => (int?)g.Target).FirstOrDefaultAsync();
            // Yeniden okumalar da sayılır (Goodreads'teki gibi); bırakılanlar sayılmaz.
            var finished = await db.ReadThroughs.AsNoTracking()
                .Where(x => x.UserId == userId && !x.Abandoned && x.FinishedAt != null)
                .Select(x => x.FinishedAt!.Value).ToListAsync();
            var read = finished.Count(f => TimeZoneInfo.ConvertTime(f, clock.LocalTimeZone).Year == y);
            return Results.Ok(new GoalDto(y, target, read));
        });

        me.MapPut("/goal", async (GoalInput body, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            if (body.Target is < 1 or > 1000 || body.Year is < 2000 or > 2100)
                return Results.Problem(title: "Hedef 1–1000 kitap olmalı.", statusCode: 400);
            var userId = user.UserId()!.Value;
            var goal = await db.ReadingGoals.FirstOrDefaultAsync(g => g.UserId == userId && g.Year == body.Year);
            if (goal is null) db.ReadingGoals.Add(new ReadingGoal { UserId = userId, Year = body.Year, Target = body.Target });
            else goal.Target = body.Target;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Kitap sayfasındaki puan ve yorumlar (katalog okuyabilen herkes görür).
        api.MapGet("/works/{id:int}/reviews", async (int id, ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            var canRead = user.HasClaim(AuthClaims.Permission, Permissions.CatalogRead)
                          || await settings.GetAsync(CatalogEndpoints.GuestAccessKey, GuestAccess.None) >= GuestAccess.Catalog;
            if (!canRead) return Results.Unauthorized();
            // Gizli yorumlar sadece sahibine görünür; puanları ortalamaya isimsiz katılır.
            // Giriş yapmamış misafirler okurların tam adını görmez (okulda çocuklar var): "Ayşe K."
            var me = user.UserId();
            var rows = await db.UserBooks.AsNoTracking()
                .Where(x => x.WorkId == id && x.Review != null && (!x.IsPrivate || x.UserId == me))
                .OrderByDescending(x => x.UserId == me).ThenByDescending(x => x.UpdatedAt).Take(100)
                .Select(x => new { x.UserId, x.User!.DisplayName, x.Rating, x.Review, x.UpdatedAt, x.HasSpoilers })
                .ToListAsync();
            return Results.Ok(rows.Select(x => new ReviewDto(x.UserId, me is null ? ShortName(x.DisplayName) : x.DisplayName,
                ShelfService.ToStars(x.Rating), x.Review, x.UpdatedAt, x.HasSpoilers, x.UserId == me)));
        }).WithTags("Katalog");

        // Uygunsuz yorumu kaldırma (puan kalır). Denetim günlüğüne yazılır.
        api.MapDelete("/works/{id:int}/reviews/{userId:int}", async (int id, int userId, KitapCellDbContext db) =>
        {
            var row = await db.UserBooks.FirstOrDefaultAsync(x => x.WorkId == id && x.UserId == userId);
            if (row?.Review is null) return Results.NotFound();
            row.Review = null;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).WithTags("Katalog").RequireAuthorization(Permissions.CatalogWrite).Audited("review.remove");

        // ── Ödünç verilen kişiler ve açık ödünçler ───────────────────────────
        var desk = api.MapGroup("").WithTags("Dolaşım").RequireAuthorization(Permissions.CirculationDesk);

        desk.MapGet("/borrowers", async (string? q, KitapCellDbContext db) =>
        {
            var query = db.Borrowers.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(b => EF.Functions.Like(b.DisplayName, $"%{term}%") || (b.User != null && b.User.MemberNo == term));
            }
            var rows = await query.OrderBy(b => b.DisplayName).Take(50)
                .Select(b => new BorrowerRow(b.Id, b.DisplayName, b.Phone, b.User != null ? b.User.MemberNo : null, b.UserId != null,
                    b.Loans.Count(l => l.ReturnedAt == null)))
                .ToListAsync();
            return Results.Ok(rows);
        });

        // Hesabı olmayan kişi ("Kerem'e verdim"). Kişisel profilin ödünç takibi için.
        desk.MapPost("/borrowers", async (NewBorrower body, KitapCellDbContext db) =>
        {
            var name = body.DisplayName?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 120) return Results.Problem(title: "Ad 1–120 karakter olmalı.", statusCode: 400);
            var b = new Borrower { DisplayName = name, Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim(), Note = body.Note?.Trim() };
            db.Borrowers.Add(b);
            await db.SaveChangesAsync();
            return Results.Ok(new BorrowerRow(b.Id, b.DisplayName, b.Phone, null, false, 0));
        }).Audited("borrower.create", details: a => a.OfType<NewBorrower>().FirstOrDefault()?.DisplayName);

        desk.MapGet("/loans/open", async (KitapCellDbContext db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var rows = await db.Loans.AsNoTracking().Where(l => l.ReturnedAt == null)
                .OrderBy(l => l.DueAt)
                .Select(l => new OpenLoanRow(l.Id, l.Copy!.Barcode, l.Copy.Edition!.WorkId, l.Copy.Edition.Work!.Title,
                    l.BorrowerId, l.Borrower!.DisplayName, l.Borrower.Phone, l.LoanedAt, l.DueAt, false))
                .ToListAsync();
            return Results.Ok(rows.Select(r => r with { Overdue = r.DueAt < now }));
        });

        // Ana sayfa kartı: geciken ve önümüzdeki 7 günde iadesi gelen ödünçlerin sayısı ve ilk 8'i.
        // (Eskiden bütün açık ödünçler indirilip tarayıcıda süzülüyordu: 2000 ödünçte ~440 KB.)
        desk.MapGet("/loans/due", async (int? take, KitapCellDbContext db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var week = now.AddDays(7);
            var n = Math.Clamp(take ?? 8, 1, 50);
            var open = db.Loans.AsNoTracking().Where(l => l.ReturnedAt == null);
            IQueryable<OpenLoanRow> Rows(IQueryable<Loan> q) => q.OrderBy(l => l.DueAt).Take(n)
                .Select(l => new OpenLoanRow(l.Id, l.Copy!.Barcode, l.Copy.Edition!.WorkId, l.Copy.Edition.Work!.Title,
                    l.BorrowerId, l.Borrower!.DisplayName, l.Borrower.Phone, l.LoanedAt, l.DueAt, l.DueAt < now));
            var overdue = open.Where(l => l.DueAt < now);
            var soon = open.Where(l => l.DueAt >= now && l.DueAt <= week);
            return Results.Ok(new DueLoans(
                await overdue.CountAsync(), await Rows(overdue).ToListAsync(),
                await soon.CountAsync(), await Rows(soon).ToListAsync()));
        });
    }
}

public sealed record DueLoans(int OverdueCount, IReadOnlyList<OpenLoanRow> Overdue, int SoonCount, IReadOnlyList<OpenLoanRow> Soon);
