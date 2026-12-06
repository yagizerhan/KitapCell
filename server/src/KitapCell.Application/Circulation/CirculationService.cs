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
    NoOpenLoan,
    HeldForSomeoneElse,
    WorkNotFound,
    NoCopies,
    AlreadyHeld,
    AlreadyBorrowed,
    HoldLimitReached,
    HoldNotFound,
    LoanNotFound,
    RenewLimitReached,
    OverdueCannotRenew,
    HasWaitingHolds,
    BorrowerInactive,
    BorrowerHasFines
}

/// <summary>Tek kayıtlı işlemlerde (ayırtma, yenileme) iş kuralı hatası.</summary>
public sealed class CirculationException(CirculationError error) : Exception(error.Message)
{
    public CirculationError Error { get; } = error;
}

public sealed record CirculationError(CirculationProblem Problem, string Message, string? Barcode = null);

public sealed record LendResult(IReadOnlyList<Loan> Loans, IReadOnlyList<CirculationError> Errors)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <param name="HoldFor">Kopya iadeyle birlikte sıradaki ayırtana ayrıldıysa onun adı: "ayırtma rafına koyun".</param>
public sealed record ReturnedItem(Loan Loan, int DaysLate, decimal Fine, int ReputationDelta, string? HoldFor = null);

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

        barcodes = barcodes.Select(b => b.Trim()).Where(b => b.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var borrower = await db.Borrowers.Include(b => b.User).FirstOrDefaultAsync(b => b.Id == borrowerId, ct);
        if (borrower is null)
            return new LendResult([], [new(CirculationProblem.BorrowerNotFound, "Üye bulunamadı.")]);
        if (borrower.User is { Status: not UserStatus.Active })
            return new LendResult([], [new(CirculationProblem.BorrowerInactive,
                borrower.User.Status == UserStatus.Disabled ? "Bu üyenin hesabı kapalı." : "Bu üyenin hesabı henüz onaylanmadı.")]);

        if (policy.FineBlockThreshold > 0)
        {
            var owed = await OutstandingFinesAsync(borrowerId, ct);
            if (owed > policy.FineBlockThreshold)
                errors.Add(new(CirculationProblem.BorrowerHasFines,
                    $"Ödenmemiş ceza sınırı aşıldı ({owed:0.##} > {policy.FineBlockThreshold:0.##})."));
        }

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

        var lookup = barcodes.Concat(barcodes.Select(b => b.ToUpperInvariant())).Distinct(StringComparer.Ordinal).ToList();
        var copies = await db.Copies.Include(c => c.Edition).Where(c => lookup.Contains(c.Barcode)).ToListAsync(ct);
        var copyIds = copies.Select(c => c.Id).ToList();
        var heldCopies = await db.Holds
            .Where(h => h.CopyId != null && copyIds.Contains(h.CopyId.Value) && h.FulfilledLoanId == null && h.CancelledAt == null)
            .ToListAsync(ct);
        foreach (var code in barcodes)
        {
            var copy = copies.FirstOrDefault(c => string.Equals(c.Barcode, code, StringComparison.OrdinalIgnoreCase));
            if (copy is null)
                errors.Add(new(CirculationProblem.CopyNotFound, "Kopya bulunamadı.", code));
            else if (copy.Status == CopyStatus.OnHold)
            {
                var hold = heldCopies.FirstOrDefault(h => h.CopyId == copy.Id);
                if (hold is null || hold.BorrowerId != borrowerId)
                    errors.Add(new(CirculationProblem.HeldForSomeoneElse, "Bu kopya başka birine ayırtıldı.", code));
            }
            else if (copy.Status != CopyStatus.Available)
                errors.Add(new(CirculationProblem.CopyNotAvailable, "Bu kopya şu an verilemez.", code));
        }

        if (errors.Count > 0) return new LendResult([], errors);

        try
        {
            return await db.ExecuteInTransactionAsync(async innerCt =>
            {
                var loans = copies.Select(copy =>
                {
                    copy.Status = CopyStatus.OnLoan;
                    var loan = new Loan
                    {
                        CopyId = copy.Id,
                        BorrowerId = borrowerId,
                        LoanedAt = now,
                        DueAt = LoanCalendar.DueAt(now, policy.LoanDays, policy),
                        LoanedByUserId = actingUserId
                    };
                    db.Loans.Add(loan);
                    return loan;
                }).ToList();

                await db.SaveChangesAsync(innerCt);

                // Bu kişinin bu eserlerdeki ayırtmaları karşılandı (hazır olsun olmasın).
                var workIds = copies.ToDictionary(c => c.Id, c => c.Edition!.WorkId);
                var lentWorks = workIds.Values.Distinct().ToList();
                var myHolds = await db.Holds
                    .Where(h => h.BorrowerId == borrowerId && lentWorks.Contains(h.WorkId) && h.FulfilledLoanId == null && h.CancelledAt == null)
                    .ToListAsync(innerCt);
                foreach (var hold in myHolds)
                {
                    var loan = loans.FirstOrDefault(l => l.CopyId == hold.CopyId) ?? loans.First(l => workIds[l.CopyId] == hold.WorkId);
                    // Başka bir kopya verildiyse, ona ayrılmış kopya sıradakine geçer.
                    if (hold.CopyId is { } heldCopyId && heldCopyId != loan.CopyId)
                    {
                        var other = await db.Copies.FirstAsync(c => c.Id == heldCopyId, innerCt);
                        if (other.Status == CopyStatus.OnHold) other.Status = CopyStatus.Available;
                    }
                    hold.FulfilledLoanId = loan.Id;
                }
                await db.SaveChangesAsync(innerCt);
                foreach (var workId in myHolds.Where(h => h.CopyId is not null).Select(h => h.WorkId).Distinct())
                    await AssignWaitingHoldsAsync(workId, policy, now, innerCt);
                if (myHolds.Count > 0) await db.SaveChangesAsync(innerCt);

                return new LendResult(loans, []);
            }, ct);
        }
        catch (DbUpdateException)
        {
            return new LendResult([], [new(CirculationProblem.CopyNotAvailable, "Bu kopya az önce başka bir işlemle ödünç verildi.")]);
        }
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

        var normalized = barcodes.Select(b => b.Trim()).Where(b => b.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var lookup = normalized.Concat(normalized.Select(b => b.ToUpperInvariant())).Distinct(StringComparer.Ordinal).ToList();

        var loans = await db.Loans
            .Include(l => l.Copy)
            .Where(l => l.ReturnedAt == null && lookup.Contains(l.Copy!.Barcode))
            .ToListAsync(ct);

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            foreach (var code in normalized)
            {
                var loan = loans.FirstOrDefault(l => string.Equals(l.Copy!.Barcode, code, StringComparison.OrdinalIgnoreCase));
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

                // Hemen iade edilen ödünç puan kazandırmaz (al-ver ile puan şişirilmesin); gecikme her zaman düşürür.
                var delta = daysLate > 0 ? policy.LateReputation
                    : (now - loan.LoanedAt).TotalHours >= policy.MinHoursForReputation ? policy.OnTimeReputation : 0;
                if (delta != 0)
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

            await db.SaveChangesAsync(innerCt);

            for (var i = 0; i < items.Count; i++)
            {
                var copy = items[i].Loan.Copy!;
                var workId = await db.Editions.Where(e => e.Id == copy.EditionId).Select(e => e.WorkId).FirstAsync(innerCt);
                var assigned = await AssignWaitingHoldsAsync(workId, policy, now, innerCt, onlyCopyId: copy.Id);
                if (assigned is not null)
                {
                    var name = await db.Borrowers.Where(b => b.Id == assigned.BorrowerId).Select(b => b.DisplayName).FirstAsync(innerCt);
                    items[i] = items[i] with { HoldFor = name };
                }
            }
            await db.SaveChangesAsync(innerCt);
        }, ct);
        return new ReturnResult(items, errors);
    }

    // ── Ayırtma ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Kişiyi esere sıraya koyar. Rafta kopya varsa hemen ona ayrılır (hazır), yoksa ilk iade edilen kopyayı bekler.
    /// </summary>
    public async Task<Hold> PlaceHoldAsync(int borrowerId, int workId, LoanPolicy policy, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var borrower = await db.Borrowers.Include(b => b.User).FirstOrDefaultAsync(b => b.Id == borrowerId, ct)
            ?? throw Fail(CirculationProblem.BorrowerNotFound, "Üye bulunamadı.");
        if (borrower.User is { Status: not UserStatus.Active })
            throw Fail(CirculationProblem.BorrowerInactive, "Hesabı etkin olmayan üye ayırtma yapamaz.");
        if (!await db.Works.AnyAsync(w => w.Id == workId, ct))
            throw Fail(CirculationProblem.WorkNotFound, "Kitap bulunamadı.");
        var usable = new[] { CopyStatus.Available, CopyStatus.OnLoan, CopyStatus.OnHold };
        if (!await db.Copies.AnyAsync(c => c.Edition!.WorkId == workId && usable.Contains(c.Status), ct))
            throw Fail(CirculationProblem.NoCopies, "Bu kitabın ödünç verilebilecek kopyası yok.");
        if (await db.Holds.AnyAsync(h => h.BorrowerId == borrowerId && h.WorkId == workId && h.FulfilledLoanId == null && h.CancelledAt == null, ct))
            throw Fail(CirculationProblem.AlreadyHeld, "Bu kitap için zaten sıradasınız.");
        if (await db.Loans.AnyAsync(l => l.BorrowerId == borrowerId && l.ReturnedAt == null && l.Copy!.Edition!.WorkId == workId, ct))
            throw Fail(CirculationProblem.AlreadyBorrowed, "Bu kitap zaten sizde.");
        var active = await db.Holds.CountAsync(h => h.BorrowerId == borrowerId && h.FulfilledLoanId == null && h.CancelledAt == null, ct);
        if (active >= policy.MaxActiveHolds)
            throw Fail(CirculationProblem.HoldLimitReached, $"En fazla {policy.MaxActiveHolds} ayırtma yapılabilir.");

        var hold = new Hold { WorkId = workId, BorrowerId = borrowerId, CreatedAt = now };
        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.Holds.Add(hold);
            await db.SaveChangesAsync(innerCt);
            await AssignWaitingHoldsAsync(workId, policy, now, innerCt);
            await db.SaveChangesAsync(innerCt);
        }, ct);
        return hold;
    }

    /// <summary>Ayırtmayı iptal eder; kişiye ayrılmış kopya varsa sıradakine geçer ya da rafa döner.</summary>
    public async Task CancelHoldAsync(int holdId, HoldCancelReason reason, LoanPolicy policy, int? borrowerId = null, CancellationToken ct = default)
    {
        var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId && h.FulfilledLoanId == null && h.CancelledAt == null, ct);
        if (hold is null || (borrowerId is not null && hold.BorrowerId != borrowerId))
            throw Fail(CirculationProblem.HoldNotFound, "Ayırtma bulunamadı.");
        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            await ReleaseAsync(hold, reason, policy, clock.GetUtcNow(), innerCt);
            await db.SaveChangesAsync(innerCt);
        }, ct);
    }

    /// <summary>Bekleme süresi dolan hazır ayırtmaları iptal eder, kopyaları sıradakine verir. İptal sayısını döner.</summary>
    public async Task<int> ExpireHoldsAsync(LoanPolicy policy, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var expired = await db.Holds
            .Where(h => h.FulfilledLoanId == null && h.CancelledAt == null && h.ExpiresAt != null && h.ExpiresAt < now)
            .ToListAsync(ct);
        if (expired.Count == 0) return 0;
        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            foreach (var hold in expired) await ReleaseAsync(hold, HoldCancelReason.Expired, policy, now, innerCt);
            await db.SaveChangesAsync(innerCt);
        }, ct);
        return expired.Count;
    }

    private async Task ReleaseAsync(Hold hold, HoldCancelReason reason, LoanPolicy policy, DateTimeOffset now, CancellationToken ct)
    {
        hold.CancelledAt = now;
        hold.CancelReason = reason;
        if (hold.CopyId is { } copyId)
        {
            var copy = await db.Copies.FirstAsync(c => c.Id == copyId, ct);
            if (copy.Status == CopyStatus.OnHold) copy.Status = CopyStatus.Available;
            await db.SaveChangesAsync(ct);
            await AssignWaitingHoldsAsync(hold.WorkId, policy, now, ct);
        }
    }

    /// <summary>
    /// Eserin rafta duran kopyalarını sırada bekleyenlere (en eski önce) ayırır.
    /// <paramref name="onlyCopyId"/> verilirse sadece o kopya ayrılır (iade anı). Ayrılan ilk ayırtmayı döner.
    /// </summary>
    private async Task<Hold?> AssignWaitingHoldsAsync(int workId, LoanPolicy policy, DateTimeOffset now, CancellationToken ct, int? onlyCopyId = null)
    {
        var waiting = await db.Holds
            .Where(h => h.WorkId == workId && h.CopyId == null && h.FulfilledLoanId == null && h.CancelledAt == null)
            .OrderBy(h => h.CreatedAt).ThenBy(h => h.Id)
            .ToListAsync(ct);
        if (waiting.Count == 0) return null;
        var copies = await db.Copies
            .Where(c => c.Edition!.WorkId == workId && c.Status == CopyStatus.Available && (onlyCopyId == null || c.Id == onlyCopyId))
            .OrderBy(c => c.Barcode)
            .ToListAsync(ct);

        Hold? first = null;
        foreach (var (hold, copy) in waiting.Zip(copies))
        {
            copy.Status = CopyStatus.OnHold;
            hold.CopyId = copy.Id;
            hold.ReadyAt = now;
            hold.ExpiresAt = now.AddDays(policy.HoldDays);
            first ??= hold;
        }
        return first;
    }

    // ── Yenileme ───────────────────────────────────────────────────────────

    /// <summary>
    /// İade tarihini LoanDays kadar uzatır. Gecikmiş kitap ve sırada bekleyeni olan kitap yenilenemez.
    /// <paramref name="borrowerId"/> verilirse ödünç o kişiye ait olmalı (üyenin kendi yenilemesi).
    /// </summary>
    public async Task<Loan> RenewAsync(int loanId, LoanPolicy policy, int? borrowerId = null, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var loan = await db.Loans.Include(l => l.Copy).ThenInclude(c => c!.Edition)
            .FirstOrDefaultAsync(l => l.Id == loanId && l.ReturnedAt == null, ct);
        if (loan is null || (borrowerId is not null && loan.BorrowerId != borrowerId))
            throw Fail(CirculationProblem.LoanNotFound, "Ödünç bulunamadı.");
        if (loan.IsOverdue(now))
            throw Fail(CirculationProblem.OverdueCannotRenew, "Gecikmiş kitap yenilenemez; önce iade edilmeli.");
        if (loan.RenewCount >= policy.MaxRenewals)
            throw Fail(CirculationProblem.RenewLimitReached, $"Bu kitap en fazla {policy.MaxRenewals} kez yenilenebilir.");
        var workId = loan.Copy!.Edition!.WorkId;
        if (await db.Holds.AnyAsync(h => h.WorkId == workId && h.CopyId == null && h.FulfilledLoanId == null && h.CancelledAt == null, ct))
            throw Fail(CirculationProblem.HasWaitingHolds, "Bu kitabı bekleyen başka biri var; yenilenemez.");

        loan.DueAt = LoanCalendar.DueAt(loan.DueAt, policy.LoanDays, policy);
        loan.RenewCount++;
        await db.SaveChangesAsync(ct);
        return loan;
    }

    // ── Kopya durumu ve kayıp ────────────────────────────────────────────────

    /// <summary>
    /// Kopyanın durumu elle değişince çağrılır. Rafa dönen kopya sıradakine ayrılır; ayırtma rafındayken
    /// kayıp/hasarlı yapılan kopyanın ayırtması sıraya geri döner ve varsa başka bir kopya aranır.
    /// </summary>
    public async Task SyncCopyAsync(int copyId, LoanPolicy policy, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var copy = await db.Copies.Include(c => c.Edition).FirstOrDefaultAsync(c => c.Id == copyId, ct);
        if (copy is null) return;
        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            var hold = await db.Holds.FirstOrDefaultAsync(h => h.CopyId == copyId && h.FulfilledLoanId == null && h.CancelledAt == null, innerCt);
            if (hold is not null && copy.Status != CopyStatus.OnHold)
            {
                hold.CopyId = null;
                hold.ReadyAt = null;
                hold.ExpiresAt = null;
                await db.SaveChangesAsync(innerCt);
            }
            await AssignWaitingHoldsAsync(copy.Edition!.WorkId, policy, now, innerCt);
            await db.SaveChangesAsync(innerCt);
        }, ct);
    }

    /// <summary>Kopyaları eklenen ya da rafa dönen eserin bekleyen ayırtmalarını dağıtır.</summary>
    public async Task SyncWorkAsync(int workId, LoanPolicy policy, CancellationToken ct = default)
    {
        await AssignWaitingHoldsAsync(workId, policy, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Ödünçteki kitap kayboldu: ödünç kapanır (gecikme ve itibar hesaplanmaz), kopya "kayıp" olur,
    /// ayarlıysa kayıp ücreti yazılır. Kitap sonradan bulunursa kopya düzenlemeden "rafta" yapılır.
    /// </summary>
    public async Task<Loan> MarkLostAsync(int loanId, LoanPolicy policy, int? actingUserId = null, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var loan = await db.Loans.Include(l => l.Copy)
            .FirstOrDefaultAsync(l => l.Id == loanId && l.ReturnedAt == null, ct)
            ?? throw Fail(CirculationProblem.LoanNotFound, "Ödünç bulunamadı.");
        loan.ReturnedAt = now;
        loan.ReturnedByUserId = actingUserId;
        loan.Note = string.IsNullOrWhiteSpace(loan.Note) ? "Kayıp" : $"{loan.Note} · Kayıp";
        loan.Copy!.Status = CopyStatus.Lost;
        if (policy.LostFee > 0)
            db.Fines.Add(new Fine { LoanId = loan.Id, Amount = policy.LostFee, Reason = "Kayıp kitap", CreatedAt = now });
        await db.SaveChangesAsync(ct);
        return loan;
    }

    public async Task<decimal> OutstandingFinesAsync(int borrowerId, CancellationToken ct = default)
    {
        // SQLite decimal toplamayı sunucuda yapamıyor; tutarlar az, bellekte toplanır.
        var amounts = await db.Fines
            .Where(f => f.Loan!.BorrowerId == borrowerId && f.PaidAt == null && f.WaivedAt == null)
            .Select(f => f.Amount).ToListAsync(ct);
        return amounts.Sum();
    }

    private static CirculationException Fail(CirculationProblem problem, string message) => new(new(problem, message));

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
