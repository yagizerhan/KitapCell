using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record TodayReport(int LoanedToday, int ReturnedToday, int Overdue, int OnLoan, int DueToday, int Copies);

public static class ReportEndpoints
{
    public static void MapReportEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/reports").WithTags("Raporlar").RequireAuthorization(Permissions.ReportsRead);

        g.MapGet("/today", async (KitapCellDbContext db, TimeProvider clock) =>
        {
            var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), clock.LocalTimeZone);
            var start = new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
            var end = start.AddDays(1);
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
    }
}
