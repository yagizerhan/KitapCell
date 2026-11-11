using System.Text;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record TodayReport(int LoanedToday, int ReturnedToday, int Overdue, int OnLoan, int DueToday, int Copies);

public sealed record ReportTotals(int Works, int Copies, int Members, int DigitalFiles, int OnLoan, int Overdue, decimal OutstandingFines);

public sealed record DayCount(DateOnly Date, int Loans, int Returns);

public sealed record RankedWork(int WorkId, string Title, int Count);

public sealed record RankedBorrower(int BorrowerId, string Name, string? ClassName, int Count);

public sealed record CategoryCount(string Name, int Works, int Loans);

public sealed record OverviewReport(int Days, ReportTotals Totals, IReadOnlyList<DayCount> ByDay,
    IReadOnlyList<RankedWork> TopWorks, IReadOnlyList<RankedBorrower> TopBorrowers, IReadOnlyList<CategoryCount> ByCategory);

public sealed record OverdueRow(int LoanId, string Barcode, int WorkId, string Title, int BorrowerId, string Borrower,
    string? MemberNo, string? ClassName, string? Email, DateTimeOffset LoanedAt, DateTimeOffset DueAt, int DaysLate);

public static class ReportEndpoints
{
    public static void MapReportEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/reports").WithTags("Raporlar").RequireAuthorization(Permissions.ReportsRead);

        g.MapGet("/today", async (KitapCellDbContext db, TimeProvider clock) =>
        {
            var (start, end) = LocalDay(clock);
            var now = clock.GetUtcNow();
            var loans = db.Loans.AsNoTracking();

            return new TodayReport(
                await loans.CountAsync(l => l.LoanedAt >= start && l.LoanedAt < end),
                await loans.CountAsync(l => l.ReturnedAt >= start && l.ReturnedAt < end),
                await loans.CountAsync(l => l.ReturnedAt == null && l.DueAt < now),
                await loans.CountAsync(l => l.ReturnedAt == null),
                await loans.CountAsync(l => l.ReturnedAt == null && l.DueAt >= start && l.DueAt < end),
                await db.Copies.CountAsync(c => c.Status != CopyStatus.Withdrawn));
        });

        // Dönem raporu. Küçük/orta kütüphane ölçeğinde (yılda birkaç bin ödünç) gruplama bellekte yapılır.
        g.MapGet("/overview", async (int? days, KitapCellDbContext db, TimeProvider clock) =>
        {
            var n = Math.Clamp(days ?? 30, 7, 366);
            var (todayStart, _) = LocalDay(clock);
            var from = todayStart.AddDays(-(n - 1));
            var now = clock.GetUtcNow();
            var tz = clock.LocalTimeZone;

            var totals = new ReportTotals(
                await db.Works.CountAsync(),
                await db.Copies.CountAsync(c => c.Status != CopyStatus.Withdrawn),
                await db.Users.CountAsync(u => u.Status != UserStatus.Disabled),
                await db.DigitalFiles.CountAsync(),
                await db.Loans.CountAsync(l => l.ReturnedAt == null),
                await db.Loans.CountAsync(l => l.ReturnedAt == null && l.DueAt < now),
                (await db.Fines.Where(f => f.PaidAt == null && f.WaivedAt == null).Select(f => f.Amount).ToListAsync()).Sum());

            var periodLoans = await db.Loans.AsNoTracking()
                .Where(l => l.LoanedAt >= from || l.ReturnedAt >= from)
                .Select(l => new
                {
                    l.LoanedAt, l.ReturnedAt, l.BorrowerId, Borrower = l.Borrower!.DisplayName,
                    ClassName = l.Borrower.User != null ? l.Borrower.User.ClassName : null,
                    l.Copy!.Edition!.WorkId, l.Copy.Edition.Work!.Title, Category = l.Copy.Edition.Work.Category!.Name
                })
                .ToListAsync();

            DateOnly Local(DateTimeOffset t) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t, tz).Date);
            var firstDay = Local(from);
            var byDay = Enumerable.Range(0, n).Select(i => firstDay.AddDays(i)).Select(d => new DayCount(d,
                periodLoans.Count(l => l.LoanedAt >= from && Local(l.LoanedAt) == d),
                periodLoans.Count(l => l.ReturnedAt is { } r && r >= from && Local(r) == d))).ToList();

            var lent = periodLoans.Where(l => l.LoanedAt >= from).ToList();
            var topWorks = lent.GroupBy(l => (l.WorkId, l.Title))
                .Select(x => new RankedWork(x.Key.WorkId, x.Key.Title, x.Count()))
                .OrderByDescending(x => x.Count).ThenBy(x => x.Title).Take(10).ToList();
            var topBorrowers = lent.GroupBy(l => (l.BorrowerId, l.Borrower, l.ClassName))
                .Select(x => new RankedBorrower(x.Key.BorrowerId, x.Key.Borrower, x.Key.ClassName, x.Count()))
                .OrderByDescending(x => x.Count).ThenBy(x => x.Name).Take(10).ToList();

            var worksByCategory = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder)
                .Select(c => new { c.Name, Works = db.Works.Count(w => w.CategoryId == c.Id) }).ToListAsync();
            var byCategory = worksByCategory
                .Select(c => new CategoryCount(c.Name, c.Works, lent.Count(l => l.Category == c.Name)))
                .Where(c => c.Works > 0 || c.Loans > 0).ToList();

            return new OverviewReport(n, totals, byDay, topWorks, topBorrowers, byCategory);
        });

        g.MapGet("/overdue", async (KitapCellDbContext db, TimeProvider clock) => await Overdue(db, clock));

        // Excel'de Türkçe karakterler bozulmasın diye UTF-8 BOM ve ';' ayırıcı.
        g.MapGet("/overdue.csv", async (KitapCellDbContext db, TimeProvider clock) =>
        {
            var rows = await Overdue(db, clock);
            var tz = clock.LocalTimeZone;
            var sb = new StringBuilder();
            sb.AppendLine("Barkod;Kitap;Üye;Üye no;Sınıf;E-posta;Veriliş;İade tarihi;Gecikme (gün)");
            foreach (var r in rows)
                sb.AppendLine(string.Join(';', Csv(r.Barcode), Csv(r.Title), Csv(r.Borrower), Csv(r.MemberNo), Csv(r.ClassName), Csv(r.Email),
                    TimeZoneInfo.ConvertTime(r.LoanedAt, tz).ToString("yyyy-MM-dd"),
                    TimeZoneInfo.ConvertTime(r.DueAt, tz).ToString("yyyy-MM-dd"), r.DaysLate));
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"gecikenler-{DateTime.Now:yyyy-MM-dd}.csv");
        });
    }

    private static async Task<List<OverdueRow>> Overdue(KitapCellDbContext db, TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        var rows = await db.Loans.AsNoTracking()
            .Where(l => l.ReturnedAt == null && l.DueAt < now)
            .Select(l => new OverdueRow(l.Id, l.Copy!.Barcode, l.Copy.Edition!.WorkId, l.Copy.Edition.Work!.Title, l.BorrowerId,
                l.Borrower!.DisplayName,
                l.Borrower.User != null ? l.Borrower.User.MemberNo : null,
                l.Borrower.User != null ? l.Borrower.User.ClassName : null,
                l.Borrower.User != null ? l.Borrower.User.Email : null,
                l.LoanedAt, l.DueAt, 0))
            .ToListAsync();
        return rows.Select(r => r with { DaysLate = (int)Math.Ceiling((now - r.DueAt).TotalDays) })
            .OrderByDescending(r => r.DaysLate).ToList();
    }

    /// <summary>Formül enjeksiyonunu (=, +, -, @ ile başlayan hücre) ve ayırıcıyı etkisizleştirir.</summary>
    internal static string Csv(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if ("=+-@\t\r".Contains(s[0])) s = "'" + s;
        return s.Contains(';') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    private static (DateTimeOffset Start, DateTimeOffset End) LocalDay(TimeProvider clock)
    {
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), clock.LocalTimeZone);
        var start = new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
        return (start, start.AddDays(1));
    }
}
