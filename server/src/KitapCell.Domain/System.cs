namespace KitapCell.Domain;

public enum LibraryProfile { Personal = 0, Institution = 1 }

/// <summary>Anahtar/değer ayar. Değer JSON olarak saklanır.</summary>
public class Setting
{
    public required string Key { get; set; }
    public required string ValueJson { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Ödünç kuralları. Tek yerde tanımlanır, masaüstü/web/API hepsi bunu kullanır.</summary>
public sealed record LoanPolicy
{
    public int LoanDays { get; init; } = 14;
    public int MaxActiveLoans { get; init; } = 3;
    public bool BlockWhenOverdue { get; init; } = true;
    public decimal FinePerDay { get; init; } = 0m;
    public int GraceDays { get; init; } = 0;
    public int OnTimeReputation { get; init; } = 5;
    public int LateReputation { get; init; } = -10;
    public int BaseReputation { get; init; } = 100;
    public int MinReputation { get; init; } = 0;
    public int MaxReputation { get; init; } = 1000;
    /// <summary>Bir ödünç en fazla kaç kez yenilenebilir (her yenileme süreyi LoanDays kadar uzatır).</summary>
    public int MaxRenewals { get; init; } = 2;
    /// <summary>İade edilen kopya ayırtanı kaç gün bekler; sonra sıradakine geçer.</summary>
    public int HoldDays { get; init; } = 3;
}

/// <summary>Kim, ne zaman, neyi değiştirdi. Silme, rol, ayar, yedek gibi önemli işlemler yazılır.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
    public string? UserName { get; set; }
    public required string Action { get; set; }
    public string? Target { get; set; }
    public string? Details { get; set; }
    public string? Ip { get; set; }
}
