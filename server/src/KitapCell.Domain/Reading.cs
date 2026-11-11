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
    /// <summary>Yarım yıldız birimiyle 1–10 (1 = ½ yıldız, 10 = 5 yıldız); boşsa puanlanmamış.</summary>
    public int? Rating { get; set; }
    public string? Review { get; set; }
    /// <summary>Yorum sadece sahibine görünür. Puan yine de ortalamaya katılır (isimsiz).</summary>
    public bool IsPrivate { get; set; }
    /// <summary>Yorum sürprizi bozuyor; başkalarına kapalı gösterilir.</summary>
    public bool HasSpoilers { get; set; }
    /// <summary>Son okumanın tarihleri (<see cref="ReadThrough"/> kayıtlarından eşitlenir).</summary>
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum ReadFormat { Paper = 0, Ebook = 1, Audio = 2 }

/// <summary>
/// Bir okuma: başlangıç, bitiş, bırakıldı mı, kâğıt kitapta kaçıncı sayfada. Yeniden okumalar ayrı kayıttır;
/// yıllık hedef ve istatistikler buradan sayılır. Tarihler elle düzeltilebilir.
/// </summary>
public class ReadThrough
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int WorkId { get; set; }
    public Work? Work { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public bool Abandoned { get; set; }
    public ReadFormat Format { get; set; }
    public int? CurrentPage { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public bool IsOpen => FinishedAt is null && !Abandoned;
}

/// <summary>KOReader'dan gelen son konum (belge kimliği = kısmi MD5). KOReader cihazları arasında aynen geri verilir.</summary>
public class KosyncProgress
{
    public int UserId { get; set; }
    public required string Document { get; set; }
    public required string Progress { get; set; }
    public double Percentage { get; set; }
    public string? Device { get; set; }
    public string? DeviceId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Günlük okuma süresi (okuyucu açıkken). Okuma serisi ve süre istatistikleri buradan.</summary>
public class ReadingDay
{
    public int UserId { get; set; }
    /// <summary>Yerel tarih, yyyyMMdd</summary>
    public int Day { get; set; }
    public long Seconds { get; set; }
}

public enum AnnotationKind { Bookmark = 0, Highlight = 1, Note = 2 }

/// <summary>Okuyucudaki yer imi, vurgu ya da not. EPUB'da CFI, PDF'te sayfa numarası.</summary>
public class Annotation
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int DigitalFileId { get; set; }
    public DigitalFile? DigitalFile { get; set; }
    public AnnotationKind Kind { get; set; }
    public required string Locator { get; set; }
    /// <summary>Vurgulanan metin ya da yer iminin bölüm adı.</summary>
    public string? Text { get; set; }
    public string? Note { get; set; }
    /// <summary>yellow, green, blue, pink, purple</summary>
    public string? Color { get; set; }
    public double Percent { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Kullanıcının kendi listesi ("Yaz tatili", "9. sınıf okuma listesi"). Herkese açık olabilir.</summary>
public class BookList
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public bool IsPublic { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<BookListItem> Items { get; set; } = [];
}

public class BookListItem
{
    public int BookListId { get; set; }
    public BookList? BookList { get; set; }
    public int WorkId { get; set; }
    public Work? Work { get; set; }
    public int Position { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

/// <summary>Yıllık okuma hedefi ("bu yıl 24 kitap").</summary>
public class ReadingGoal
{
    public int UserId { get; set; }
    public int Year { get; set; }
    public int Target { get; set; }
}
