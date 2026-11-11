using System.Security.Claims;
using KitapCell.Application.Circulation;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record HoldDto(int Id, int WorkId, string Title, int BorrowerId, string Borrower, string? MemberNo,
    DateTimeOffset CreatedAt, string? Barcode, DateTimeOffset? ReadyAt, DateTimeOffset? ExpiresAt, int QueuePosition);

public sealed record MyLoanDto(int Id, int WorkId, string Barcode, string Title, DateTimeOffset LoanedAt, DateTimeOffset DueAt,
    bool Overdue, int RenewCount, bool CanRenew, string? RenewBlockedReason);

public sealed record MyCirculation(int BorrowerId, int Reputation, int MaxActiveLoans, decimal OutstandingFines,
    IReadOnlyList<MyLoanDto> Loans, IReadOnlyList<HoldDto> Holds, IReadOnlyList<HistoryItem> History);

public sealed record HistoryItem(int WorkId, string Title, DateTimeOffset LoanedAt, DateTimeOffset? ReturnedAt, int DaysLate);

public sealed record NewHold(int BorrowerId, int WorkId);

/// <summary>Ayırtma ve yenileme: üyenin kendi işlemleri (/me) ve ödünç masası.</summary>
public static class HoldEndpoints
{
    public static void MapHoldEndpoints(this RouteGroupBuilder api)
    {
        // ── Üyenin kendisi ───────────────────────────────────────────────────
        var me = api.MapGroup("/me").WithTags("Hesabım").RequireAuthorization();

        me.MapGet("/circulation", async (ClaimsPrincipal user, KitapCellDbContext db, CirculationService circulation,
            SettingsStore settings, TimeProvider clock) =>
        {
            var borrower = await MyBorrowerAsync(user, db);
            if (borrower is null) return Results.NotFound();
            var policy = await settings.GetLoanPolicyAsync();
            var now = clock.GetUtcNow();

            var loans = await db.Loans.AsNoTracking()
                .Where(l => l.BorrowerId == borrower.Id && l.ReturnedAt == null)
                .Select(l => new { l.Id, l.Copy!.Edition!.WorkId, l.Copy.Barcode, l.Copy.Edition.Work!.Title, l.LoanedAt, l.DueAt, l.RenewCount })
                .ToListAsync();
            var workIds = loans.Select(l => l.WorkId).ToList();
            var waitedWorks = await db.Holds.AsNoTracking()
                .Where(h => workIds.Contains(h.WorkId) && h.CopyId == null && h.FulfilledLoanId == null && h.CancelledAt == null)
                .Select(h => h.WorkId).Distinct().ToListAsync();

            var myLoans = loans.OrderBy(l => l.DueAt).Select(l =>
            {
                string? reason = l.DueAt < now ? "Gecikmiş kitap yenilenemez."
                    : l.RenewCount >= policy.MaxRenewals ? "Yenileme hakkı doldu."
                    : waitedWorks.Contains(l.WorkId) ? "Bu kitabı bekleyen var."
                    : null;
                return new MyLoanDto(l.Id, l.WorkId, l.Barcode, l.Title, l.LoanedAt, l.DueAt, l.DueAt < now, l.RenewCount, reason is null, reason);
            }).ToList();

            var history = await db.Loans.AsNoTracking()
                .Where(l => l.BorrowerId == borrower.Id && l.ReturnedAt != null)
                .OrderByDescending(l => l.ReturnedAt).Take(50)
                .Select(l => new { l.Copy!.Edition!.WorkId, l.Copy.Edition.Work!.Title, l.LoanedAt, l.ReturnedAt, l.DueAt })
                .ToListAsync();
            var fines = await db.Fines.AsNoTracking()
                .Where(f => f.Loan!.BorrowerId == borrower.Id && f.PaidAt == null && f.WaivedAt == null)
                .Select(f => f.Amount).ToListAsync();

            return Results.Ok(new MyCirculation(borrower.Id,
                await circulation.GetReputationAsync(borrower.Id, policy),
                borrower.MaxActiveLoans ?? policy.MaxActiveLoans, fines.Sum(), myLoans,
                await HoldsAsync(db, h => h.BorrowerId == borrower.Id),
                history.Select(h => new HistoryItem(h.WorkId, h.Title, h.LoanedAt, h.ReturnedAt,
                    h.ReturnedAt > h.DueAt ? (int)Math.Ceiling((h.ReturnedAt.Value - h.DueAt).TotalDays) : 0)).ToList()));
        });

        me.MapPost("/loans/{id:int}/renew", async (int id, ClaimsPrincipal user, KitapCellDbContext db,
            CirculationService circulation, SettingsStore settings) =>
        {
            var borrower = await MyBorrowerAsync(user, db);
            if (borrower is null) return Results.NotFound();
            return await Run(async () =>
            {
                var loan = await circulation.RenewAsync(id, await settings.GetLoanPolicyAsync(), borrower.Id);
                return Results.Ok(new { loan.Id, loan.DueAt, loan.RenewCount });
            });
        });

        me.MapPost("/holds", async (NewHoldSelf body, ClaimsPrincipal user, KitapCellDbContext db,
            CirculationService circulation, SettingsStore settings) =>
        {
            if (await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution) != LibraryProfile.Institution)
                return Results.Problem(title: "Ayırtma kurum profilinde kullanılır.", statusCode: 400);
            var borrower = await MyBorrowerAsync(user, db);
            if (borrower is null) return Results.NotFound();
            return await Run(async () =>
            {
                var hold = await circulation.PlaceHoldAsync(borrower.Id, body.WorkId, await settings.GetLoanPolicyAsync());
                return Results.Ok(new { hold.Id, hold.ReadyAt, hold.ExpiresAt });
            });
        });

        me.MapDelete("/holds/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db,
            CirculationService circulation, SettingsStore settings) =>
        {
            var borrower = await MyBorrowerAsync(user, db);
            if (borrower is null) return Results.NotFound();
            return await Run(async () =>
            {
                await circulation.CancelHoldAsync(id, HoldCancelReason.ByBorrower, await settings.GetLoanPolicyAsync(), borrower.Id);
                return Results.NoContent();
            });
        });

        // ── Ödünç masası ─────────────────────────────────────────────────────
        var desk = api.MapGroup("").WithTags("Dolaşım").RequireAuthorization(Permissions.CirculationDesk);

        desk.MapGet("/holds", async (KitapCellDbContext db) => Results.Ok(await HoldsAsync(db, _ => true)));

        desk.MapPost("/holds", async (NewHold body, CirculationService circulation, SettingsStore settings) =>
            await Run(async () =>
            {
                var hold = await circulation.PlaceHoldAsync(body.BorrowerId, body.WorkId, await settings.GetLoanPolicyAsync());
                return Results.Ok(new { hold.Id, hold.ReadyAt, hold.ExpiresAt });
            }));

        desk.MapDelete("/holds/{id:int}", async (int id, CirculationService circulation, SettingsStore settings) =>
            await Run(async () =>
            {
                await circulation.CancelHoldAsync(id, HoldCancelReason.ByStaff, await settings.GetLoanPolicyAsync());
                return Results.NoContent();
            }))
            .Audited("hold.cancel");

        desk.MapPost("/loans/{id:int}/renew", async (int id, CirculationService circulation, SettingsStore settings) =>
            await Run(async () =>
            {
                var loan = await circulation.RenewAsync(id, await settings.GetLoanPolicyAsync());
                return Results.Ok(new { loan.Id, loan.DueAt, loan.RenewCount });
            }));

        desk.MapPost("/loans/{id:int}/lost", async (int id, ClaimsPrincipal user, CirculationService circulation, SettingsStore settings) =>
            await Run(async () =>
            {
                var loan = await circulation.MarkLostAsync(id, await settings.GetLoanPolicyAsync(), user.UserId());
                return Results.Ok(new { loan.Id });
            }))
            .Audited("loan.lost");
    }

    /// <summary>Etkin ayırtmalar; sıra numarası eser bazında, bekleyenler arasında hesaplanır (hazırlar 0).</summary>
    internal static async Task<List<HoldDto>> HoldsAsync(KitapCellDbContext db, System.Linq.Expressions.Expression<Func<Hold, bool>> filter)
    {
        var active = db.Holds.AsNoTracking().Where(h => h.FulfilledLoanId == null && h.CancelledAt == null);
        var rows = await active.Where(filter)
            .OrderBy(h => h.ReadyAt == null).ThenBy(h => h.CreatedAt)
            .Select(h => new
            {
                h.Id, h.WorkId, h.Work!.Title, h.BorrowerId, Borrower = h.Borrower!.DisplayName,
                MemberNo = h.Borrower.User != null ? h.Borrower.User.MemberNo : null,
                h.CreatedAt, Barcode = h.Copy != null ? h.Copy.Barcode : null, h.ReadyAt, h.ExpiresAt,
                Ahead = active.Count(o => o.WorkId == h.WorkId && o.CopyId == null && (o.CreatedAt < h.CreatedAt || (o.CreatedAt == h.CreatedAt && o.Id < h.Id)))
            })
            .ToListAsync();
        return rows.Select(r => new HoldDto(r.Id, r.WorkId, r.Title, r.BorrowerId, r.Borrower, r.MemberNo, r.CreatedAt,
            r.Barcode, r.ReadyAt, r.ExpiresAt, r.ReadyAt is null ? r.Ahead + 1 : 0)).ToList();
    }

    internal static Task<Borrower?> MyBorrowerAsync(ClaimsPrincipal user, KitapCellDbContext db)
    {
        var id = user.UserId();
        return db.Borrowers.AsNoTracking().FirstOrDefaultAsync(b => b.UserId == id);
    }

    internal static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (CirculationException ex)
        {
            var status = ex.Error.Problem is CirculationProblem.HoldNotFound or CirculationProblem.LoanNotFound
                or CirculationProblem.WorkNotFound or CirculationProblem.BorrowerNotFound ? 404 : 409;
            return Results.Problem(title: ex.Message, statusCode: status,
                extensions: new Dictionary<string, object?> { ["problem"] = ex.Error.Problem });
        }
    }
}

public sealed record NewHoldSelf(int WorkId);

/// <summary>Bekleme süresi dolan ayırtmaları saatte bir iptal eder.</summary>
public sealed class HoldExpiryService(IServiceScopeFactory scopes, ILogger<HoldExpiryService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var settings = scope.ServiceProvider.GetRequiredService<SettingsStore>();
                var circulation = scope.ServiceProvider.GetRequiredService<CirculationService>();
                var n = await circulation.ExpireHoldsAsync(await settings.GetLoanPolicyAsync(), stoppingToken);
                if (n > 0) log.LogInformation("{Count} ayırtmanın süresi doldu", n);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { log.LogError(ex, "Ayırtma süre kontrolü başarısız"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
