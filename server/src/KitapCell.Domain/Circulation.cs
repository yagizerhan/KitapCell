namespace KitapCell.Domain;

/// <summary>
/// Ödünç alan kişi. Hesabı olan bir üye olabilir (UserId dolu) ya da kişisel profilde
/// sadece adı bilinen biri ("Kerem'e verdim").
/// </summary>
public class Borrower
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    public required string DisplayName { get; set; }
    public string? Phone { get; set; }
    public string? Note { get; set; }
    /// <summary>Kişiye özel ödünç sınırı; boşsa ayarlardaki varsayılan geçerli.</summary>
    public int? MaxActiveLoans { get; set; }

    public List<Loan> Loans { get; set; } = [];
    public List<ReputationEvent> ReputationEvents { get; set; } = [];
}

/// <summary>
/// Bir kopyanın bir kişiye ödünç verilmesi. Durum saklanmaz, tarihlerden hesaplanır.
/// </summary>
public class Loan
{
    public int Id { get; set; }
    public int CopyId { get; set; }
    public Copy? Copy { get; set; }
    public int BorrowerId { get; set; }
    public Borrower? Borrower { get; set; }
    public DateTimeOffset LoanedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? ReturnedAt { get; set; }
    public int? LoanedByUserId { get; set; }
    public int? ReturnedByUserId { get; set; }
    public int RenewCount { get; set; }
    public string? Note { get; set; }

    public bool IsOpen => ReturnedAt is null;

    public bool IsOverdue(DateTimeOffset now) => ReturnedAt is null && DueAt < now;

    /// <summary>Gecikme gün sayısı (iade edildiyse iade anına göre).</summary>
    public int DaysLate(DateTimeOffset now)
    {
        var end = ReturnedAt ?? now;
        if (end <= DueAt) return 0;
        return (int)Math.Ceiling((end - DueAt).TotalDays);
    }
}

public class Fine
{
    public int Id { get; set; }
    public int LoanId { get; set; }
    public Loan? Loan { get; set; }
    public decimal Amount { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? WaivedAt { get; set; }
    public int? WaivedByUserId { get; set; }

    public bool IsOutstanding => PaidAt is null && WaivedAt is null;
}

public enum ReputationReason { OnTimeReturn = 0, LateReturn = 1, Manual = 2 }

/// <summary>İtibar puanındaki her değişiklik bir olaydır; puan bunların toplamıdır.</summary>
public class ReputationEvent
{
    public int Id { get; set; }
    public int BorrowerId { get; set; }
    public Borrower? Borrower { get; set; }
    public int Delta { get; set; }
    public ReputationReason Reason { get; set; }
    public int? LoanId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Ayırtma (sıra). Kişi bir esere sıraya girer; bir kopya müsait olunca kendisine ayrılır (CopyId, ReadyAt)
/// ve ExpiresAt'e kadar bekletilir. Ödünç verilince FulfilledLoanId, iptal/süre dolunca CancelledAt dolar.
/// </summary>
public class Hold
{
    public int Id { get; set; }
    public int WorkId { get; set; }
    public Work? Work { get; set; }
    public int BorrowerId { get; set; }
    public Borrower? Borrower { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int? CopyId { get; set; }
    public Copy? Copy { get; set; }
    public DateTimeOffset? ReadyAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public int? FulfilledLoanId { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public HoldCancelReason? CancelReason { get; set; }

    public bool IsActive => FulfilledLoanId is null && CancelledAt is null;
    public bool IsReady => IsActive && ReadyAt is not null;
}

public enum HoldCancelReason { ByBorrower = 0, ByStaff = 1, Expired = 2 }
