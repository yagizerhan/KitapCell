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
