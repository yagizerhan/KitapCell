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
    /// <summary>Bir kişinin aynı anda en fazla kaç etkin ayırtması olabilir.</summary>
    public int MaxActiveHolds { get; init; } = 3;
    /// <summary>Ödenmemiş ceza bu tutarı aşarsa yeni ödünç verilmez. 0 = kapalı.</summary>
    public decimal FineBlockThreshold { get; init; } = 0m;
    /// <summary>Kayıp bildirilen kitap için yazılan ücret. 0 = ücret yok.</summary>
    public decimal LostFee { get; init; } = 0m;
    /// <summary>Bundan kısa süren ödünçler (saat) itibar puanı kazandırmaz; al-ver ile puan şişirilmesin.</summary>
    public int MinHoursForReputation { get; init; } = 24;
    /// <summary>Son tarih bu saat dilimine göre gün sonuna konur (IANA ya da Windows adı).</summary>
    public string TimeZone { get; init; } = "Europe/Istanbul";
    /// <summary>Kütüphanenin kapalı olduğu haftanın günleri (0 = pazar … 6 = cumartesi). Son tarih açık güne kayar.</summary>
    public int[] ClosedWeekdays { get; init; } = [];
    /// <summary>Tatil günleri, "yyyy-MM-dd". Son tarih bunlara denk gelirse sonraki açık güne kayar.</summary>
    public string[] Holidays { get; init; } = [];
}

/// <summary>Son tarih hesabı: yerel takvim günü + kapalı günler, gün sonunda (23:59:59) biter.</summary>
public static class LoanCalendar
{
    public static TimeZoneInfo Zone(LoanPolicy policy)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(policy.TimeZone); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    public static DateTimeOffset DueAt(DateTimeOffset from, int days, LoanPolicy policy)
    {
        var zone = Zone(policy);
        var local = TimeZoneInfo.ConvertTime(from, zone);
        var date = DateOnly.FromDateTime(local.DateTime).AddDays(Math.Max(0, days));
        var holidays = policy.Holidays.Select(h => DateOnly.TryParse(h, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : (DateOnly?)null)
            .Where(d => d is not null).Select(d => d!.Value).ToHashSet();
        var closed = policy.ClosedWeekdays.Where(d => d is >= 0 and <= 6).ToHashSet();
        // Her gün kapalıysa sonsuz döngüye girmeyelim.
        for (var i = 0; i < 366 && (closed.Contains((int)date.DayOfWeek) || holidays.Contains(date)); i++)
            date = date.AddDays(1);
        var endLocal = date.ToDateTime(new TimeOnly(23, 59, 59));
        return new DateTimeOffset(endLocal, zone.GetUtcOffset(endLocal)).ToUniversalTime();
    }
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

/// <summary>Opsiyonel harici bildirim kanalları (SMTP e-posta ve Webhook). Parolalar şifreli saklanır.</summary>
public sealed record ExternalNotificationConfig
{
    public bool SmtpEnabled { get; init; }
    public string SmtpHost { get; init; } = "";
    public int SmtpPort { get; init; } = 587;
    public bool SmtpUseSsl { get; init; } = true;
    public string? SmtpUser { get; init; }
    public string? SmtpPasswordEncrypted { get; init; }
    public string? SmtpFromEmail { get; init; }
    public string? SmtpFromName { get; init; }
    public bool WebhookEnabled { get; init; }
    public string? WebhookUrl { get; init; }
    public string? WebhookSecretEncrypted { get; init; }
    public NotificationType[] EnabledTypes { get; init; } =
        [NotificationType.DueSoon, NotificationType.Overdue, NotificationType.HoldReady, NotificationType.FineAdded];
}
