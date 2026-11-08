namespace KitapCell.Domain;

/// <summary>
/// "Kaldığın yer": kullanıcının bir dijital dosyadaki konumu. Cihazlar arası eşitlenir.
/// EPUB için CFI, PDF için sayfa numarası (metin olarak) saklanır.
/// </summary>
public class ReadingProgress
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public int DigitalFileId { get; set; }
    public DigitalFile? DigitalFile { get; set; }
    public required string Locator { get; set; }
    /// <summary>0–1 arası ilerleme.</summary>
    public double Percent { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? DeviceLabel { get; set; }
}

public enum ReadingStatus { WantToRead = 0, Reading = 1, Read = 2, Abandoned = 3 }

/// <summary>
/// Kişinin bir eserle ilişkisi: okuma durumu, puanı ve yorumu. Kişisel "kitaplığım" rafları ve
/// kitap sayfasındaki puan/yorumlar buradan gelir. (Ayrı Shelf/ShelfItem tabloları yerine tek tablo.)
/// </summary>
public class UserBook
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public int WorkId { get; set; }
    public Work? Work { get; set; }
    public ReadingStatus Status { get; set; }
    /// <summary>1–5 arası; boşsa puanlanmamış.</summary>
    public int? Rating { get; set; }
    public string? Review { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Yıllık okuma hedefi ("bu yıl 24 kitap").</summary>
public class ReadingGoal
{
    public int UserId { get; set; }
    public int Year { get; set; }
    public int Target { get; set; }
}
