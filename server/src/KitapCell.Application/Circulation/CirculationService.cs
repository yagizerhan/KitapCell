using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application.Circulation;

public enum CirculationProblem
{
    BorrowerNotFound,
    CopyNotFound,
    CopyNotAvailable,
    LimitReached,
    BorrowerHasOverdue,
    NoOpenLoan
}

public sealed record CirculationError(CirculationProblem Problem, string Message, string? Barcode = null);

public sealed record LendResult(IReadOnlyList<Loan> Loans, IReadOnlyList<CirculationError> Errors)
{
    public bool Succeeded => Errors.Count == 0;
}

public sealed record ReturnedItem(Loan Loan, int DaysLate, decimal Fine, int ReputationDelta);

public sealed record ReturnResult(IReadOnlyList<ReturnedItem> Items, IReadOnlyList<CirculationError> Errors);

/// <summary>
/// Ödünç ve iade kurallarının tek yeri. v1'de bu kurallar üç ayrı yerde yazılmıştı
/// ve ceza/itibar kodu hiç çağrılmıyordu; v2'de masaüstü, web ve API hepsi buradan geçer.
/// </summary>
public sealed class CirculationService(IAppDbContext db, TimeProvider clock)
{
    public async Task<LendResult> LendAsync(
        int borrowerId,
        IReadOnlyCollection<string> barcodes,
        LoanPolicy policy,
        int? actingUserId = null,
        CancellationToken ct = default)
    {
        var errors = new List<CirculationError>();
        var now = clock.GetUtcNow();

        var borrower = await db.Borrowers.FirstOrDefaultAsync(b => b.Id == borrowerId, ct);
        if (borrower is null)
            return new LendResult([], [new(CirculationProblem.BorrowerNotFound, "Üye bulunamadı.")]);

        var openLoans = await db.Loans
            .Where(l => l.BorrowerId == borrowerId && l.ReturnedAt == null)
            .ToListAsync(ct);

        if (policy.BlockWhenOverdue && openLoans.Any(l => l.DueAt < now))
            errors.Add(new(CirculationProblem.BorrowerHasOverdue,
                "Gecikmiş kitabı olan üyeye yeni ödünç verilemez."));

        var limit = borrower.MaxActiveLoans ?? policy.MaxActiveLoans;
        if (openLoans.Count + barcodes.Count > limit)
            errors.Add(new(CirculationProblem.LimitReached,
                $"Ödünç sınırı aşılıyor ({openLoans.Count} + {barcodes.Count} > {limit})."));

        var copies = await db.Copies.Where(c => barcodes.Contains(c.Barcode)).ToListAsync(ct);
        foreach (var code in barcodes)
        {
            var copy = copies.FirstOrDefault(c => c.Barcode == code);
            if (copy is null)
                errors.Add(new(CirculationProblem.CopyNotFound, "Kopya bulunamadı.", code));
            else if (copy.Status != CopyStatus.Available)
                errors.Add(new(CirculationProblem.CopyNotAvailable, "Bu kopya şu an verilemez.", code));
        }

        if (errors.Count > 0) return new LendResult([], errors);

        var loans = copies.Select(copy =>
        {
            copy.Status = CopyStatus.OnLoan;
            var loan = new Loan
            {
                CopyId = copy.Id,
                BorrowerId = borrowerId,
                LoanedAt = now,
                DueAt = now.AddDays(policy.LoanDays),
                LoanedByUserId = actingUserId
            };
            db.Loans.Add(loan);
            return loan;
        }).ToList();

        await db.SaveChangesAsync(ct);
        return new LendResult(loans, []);
    }

    public async Task<ReturnResult> ReturnAsync(
        IReadOnlyCollection<string> barcodes,
        LoanPolicy policy,
        int? actingUserId = null,
        CancellationToken ct = default)
    {
        var errors = new List<CirculationError>();
        var items = new List<ReturnedItem>();
        var now = clock.GetUtcNow();

        var loans = await db.Loans
            .Include(l => l.Copy)
            .Where(l => l.ReturnedAt == null && barcodes.Contains(l.Copy!.Barcode))
            .ToListAsync(ct);

        foreach (var code in barcodes)
        {
            var loan = loans.FirstOrDefault(l => l.Copy!.Barcode == code);
            if (loan is null)
            {
                errors.Add(new(CirculationProblem.NoOpenLoan, "Bu kopyanın açık ödüncü yok.", code));
                continue;
            }

            loan.ReturnedAt = now;
            loan.ReturnedByUserId = actingUserId;
            loan.Copy!.Status = CopyStatus.Available;

            var daysLate = Math.Max(0, loan.DaysLate(now) - policy.GraceDays);
            var fine = daysLate * policy.FinePerDay;
            if (fine > 0)
            {
                db.Fines.Add(new Fine
                {
                    LoanId = loan.Id,
                    Amount = fine,
                    Reason = $"{daysLate} gün gecikme",
                    CreatedAt = now
                });
            }

            var delta = daysLate > 0 ? policy.LateReputation : policy.OnTimeReputation;
            db.ReputationEvents.Add(new ReputationEvent
            {
                BorrowerId = loan.BorrowerId,
                Delta = delta,
                Reason = daysLate > 0 ? ReputationReason.LateReturn : ReputationReason.OnTimeReturn,
                LoanId = loan.Id,
                CreatedAt = now
            });

            items.Add(new ReturnedItem(loan, daysLate, fine, delta));
        }

        await db.SaveChangesAsync(ct);
        return new ReturnResult(items, errors);
    }

    /// <summary>Taban puan + olayların toplamı, sınırlar içine kırpılmış.</summary>
    public async Task<int> GetReputationAsync(int borrowerId, LoanPolicy policy, CancellationToken ct = default)
    {
        var deltas = await db.ReputationEvents
            .Where(e => e.BorrowerId == borrowerId)
            .OrderBy(e => e.Id)
            .Select(e => e.Delta)
            .ToListAsync(ct);
        return ComputeReputation(deltas, policy);
    }

    /// <summary>
    /// Olayları sırayla uygular ve her adımda kırpar; böylece 0'a düşmüş biri
    /// sonraki iyi iadelerde hemen yükselir (borç birikmez).
    /// </summary>
    public static int ComputeReputation(IEnumerable<int> deltas, LoanPolicy policy)
    {
        var score = policy.BaseReputation;
        foreach (var d in deltas)
            score = Math.Clamp(score + d, policy.MinReputation, policy.MaxReputation);
        return score;
    }
}
