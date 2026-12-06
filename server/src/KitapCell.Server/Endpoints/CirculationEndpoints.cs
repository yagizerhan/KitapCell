using System.Security.Claims;
using KitapCell.Application.Circulation;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record LendRequest(int BorrowerId, IReadOnlyList<string> Barcodes);

public sealed record ReturnRequest(IReadOnlyList<string> Barcodes);

public sealed record LoanDto(int Id, string Barcode, string Title, DateTimeOffset LoanedAt, DateTimeOffset DueAt, bool Overdue);

public sealed record BorrowerSummary(int Id, string DisplayName, string? MemberNo, string? ClassName,
    int Reputation, int ActiveLoans, int MaxActiveLoans, decimal OutstandingFines, IReadOnlyList<LoanDto> Loans);

public sealed record ScanResult(string Kind, BorrowerSummary? Borrower, ScannedCopy? Copy);

public sealed record ScannedCopy(int Id, string Barcode, string Title, CopyStatus Status, string? Location);

public sealed record ReturnedDto(string Barcode, string Title, int DaysLate, decimal Fine, int ReputationDelta, string? HoldFor);

public static class CirculationEndpoints
{
    public static void MapCirculationEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("").WithTags("Dolaşım").RequireAuthorization(Permissions.CirculationDesk);

        // Ödünç masası: okutulan kod üye kartı mı kitap barkodu mu?
        g.MapGet("/desk/scan/{code}", async (string code, KitapCellDbContext db, CirculationService circulation,
            SettingsStore settings, TimeProvider clock) =>
        {
            code = code.Trim();
            var upper = code.ToUpperInvariant();
            var copy = await db.Copies.AsNoTracking().Include(c => c.Edition).ThenInclude(e => e!.Work)
                .FirstOrDefaultAsync(c => c.Barcode == code || c.Barcode == upper);
            if (copy is not null)
                return Results.Ok(new ScanResult("copy", null,
                    new ScannedCopy(copy.Id, copy.Barcode, copy.Edition!.Work!.Title, copy.Status, copy.Location)));

            var borrower = await db.Borrowers.AsNoTracking().Include(b => b.User)
                .FirstOrDefaultAsync(b => b.User != null && b.User.MemberNo == code);
            if (borrower is not null)
                return Results.Ok(new ScanResult("borrower",
                    await Summarize(borrower, db, circulation, settings, clock), null));

            return Results.Problem(title: "Bu kodla eşleşen üye veya kitap yok.", statusCode: 404);
        });

        g.MapGet("/borrowers/{id:int}", async (int id, KitapCellDbContext db, CirculationService circulation,
            SettingsStore settings, TimeProvider clock) =>
        {
            var borrower = await db.Borrowers.AsNoTracking().Include(b => b.User).FirstOrDefaultAsync(b => b.Id == id);
            return borrower is null
                ? Results.NotFound()
                : Results.Ok(await Summarize(borrower, db, circulation, settings, clock));
        });

        g.MapPost("/loans", async (LendRequest req, ClaimsPrincipal user, CirculationService circulation,
            SettingsStore settings) =>
        {
            var policy = await settings.GetLoanPolicyAsync();
            var result = await circulation.LendAsync(req.BorrowerId, req.Barcodes, policy, user.UserId());
            if (!result.Succeeded)
                return Results.Problem(title: "Ödünç verilemedi.", statusCode: 422,
                    extensions: new Dictionary<string, object?> { ["errors"] = result.Errors });
            return Results.Ok(result.Loans.Select(l => new { l.Id, l.CopyId, l.DueAt }));
        });

        g.MapPost("/loans/return", async (ReturnRequest req, ClaimsPrincipal user, CirculationService circulation,
            SettingsStore settings, KitapCellDbContext db, KitapCell.Application.Social.ActivityService activity) =>
        {
            var policy = await settings.GetLoanPolicyAsync();
            var result = await circulation.ReturnAsync(req.Barcodes, policy, user.UserId());
            // Ayırtmaya gitmeyen, rafa dönen kitap: "okuyacağım" rafına koyanlara haber ver.
            foreach (var item in result.Items.Where(i => i.HoldFor is null))
            {
                var workId = await db.Editions.Where(e => e.Id == item.Loan.Copy!.EditionId).Select(e => e.WorkId).FirstAsync();
                await activity.WantedAvailableAsync(workId);
            }
            var lookup = req.Barcodes.Select(b => b.Trim()).Where(b => b.Length > 0)
                .SelectMany(b => new[] { b, b.ToUpperInvariant() }).Distinct(StringComparer.Ordinal).ToList();
            var titles = (await db.Copies.AsNoTracking()
                .Where(c => lookup.Contains(c.Barcode))
                .Select(c => new { c.Barcode, c.Edition!.Work!.Title })
                .ToListAsync())
                .ToDictionary(x => x.Barcode, x => x.Title, StringComparer.OrdinalIgnoreCase);
            return Results.Ok(new
            {
                returned = result.Items.Select(i => new ReturnedDto(i.Loan.Copy!.Barcode,
                    titles.GetValueOrDefault(i.Loan.Copy!.Barcode, ""), i.DaysLate, i.Fine, i.ReputationDelta, i.HoldFor)),
                errors = result.Errors
            });
        });
    }

    internal static async Task<BorrowerSummary> Summarize(Borrower b, KitapCellDbContext db,
        CirculationService circulation, SettingsStore settings, TimeProvider clock)
    {
        var policy = await settings.GetLoanPolicyAsync();
        var now = clock.GetUtcNow();
        var loans = await db.Loans.AsNoTracking()
            .Where(l => l.BorrowerId == b.Id && l.ReturnedAt == null)
            .Select(l => new { l.Id, l.Copy!.Barcode, l.Copy.Edition!.Work!.Title, l.LoanedAt, l.DueAt })
            .ToListAsync();
        var fines = await db.Fines.AsNoTracking()
            .Where(f => f.Loan!.BorrowerId == b.Id && f.PaidAt == null && f.WaivedAt == null)
            .Select(f => f.Amount).ToListAsync();

        return new BorrowerSummary(b.Id, b.DisplayName, b.User?.MemberNo, b.User?.ClassName,
            await circulation.GetReputationAsync(b.Id, policy),
            loans.Count, b.MaxActiveLoans ?? policy.MaxActiveLoans, fines.Sum(),
            loans.OrderBy(l => l.DueAt)
                .Select(l => new LoanDto(l.Id, l.Barcode, l.Title, l.LoanedAt, l.DueAt, l.DueAt < now)).ToList());
    }
}
