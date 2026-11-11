namespace KitapCell.Domain;

/// <summary>Bir eser: "Aylak Adam". Puan, yorum ve etiketler esere bağlıdır.</summary>
public class Work
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public string? Subtitle { get; set; }
    public string? OriginalTitle { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public int? SeriesId { get; set; }
    public Series? Series { get; set; }
    public decimal? SeriesIndex { get; set; }
    public string? Description { get; set; }
    public string Language { get; set; } = "tr";
    public int? FirstPublishedYear { get; set; }
    /// <summary>Ad, alt başlık, özgün ad ve yazarların <see cref="TextFold"/> ile sadeleştirilmiş hâli.</summary>
    public string SearchText { get; set; } = "";
    /// <summary>
    /// Yazar adları sırasıyla, satır sonuyla ayrılmış. Listelerde yazarları WorkAuthors+Authors birleştirmesi olmadan
    /// göstermek için (EF o birleştirmeyi her sorguda bütün tablo üzerinden kuruyordu: liste başına ~16 ms).
    /// </summary>
    public string AuthorNames { get; set; } = "";
    /// <summary>İlk yazarın sıralama adı ("yazara göre" sıralama için).</summary>
    public string? AuthorSort { get; set; }
    public double RatingAvg { get; set; }
    public int RatingCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public List<WorkAuthor> Authors { get; set; } = [];
    public List<Edition> Editions { get; set; } = [];
    public List<WorkTag> Tags { get; set; } = [];

    public static IReadOnlyList<string> SplitAuthors(string? names) =>
        string.IsNullOrEmpty(names) ? [] : names.Split('\n');

    public static string? FirstAuthor(string? names) => string.IsNullOrEmpty(names) ? null : names.Split('\n')[0];

    /// <summary>Yazarlar (Author ile) yüklüyken çağrılır; arama metnini ve yazar alanlarını yeniler.</summary>
    public void RefreshSearchText()
    {
        var ordered = Authors.OrderBy(a => a.Position).Where(a => a.Author is not null).ToList();
        AuthorNames = string.Join('\n', ordered.Select(a => a.Author!.Name));
        AuthorSort = ordered.FirstOrDefault()?.Author!.SortName;
        SearchText = TextFold.Fold(string.Join(' ',
            new[] { Title, Subtitle, OriginalTitle, Series?.Name }
                .Concat(Authors.Select(a => a.Author?.Name))
                .Concat(Tags.Select(t => t.Tag?.Name))
                .Where(s => !string.IsNullOrWhiteSpace(s))));
    }
}

public enum AuthorRole { Author = 0, Translator = 1, Editor = 2, Illustrator = 3 }

public class Author
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string SortName { get; set; }
    public string? Bio { get; set; }
}

public class WorkAuthor
{
    public int WorkId { get; set; }
    public Work? Work { get; set; }
    public int AuthorId { get; set; }
    public Author? Author { get; set; }
    public AuthorRole Role { get; set; }
    public int Position { get; set; }
}

public class Series
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary><see cref="TextFold"/> ile sadeleştirilmiş ad; aynı seri iki kez açılmasın.</summary>
    public required string NameKey { get; set; }
    public string? Description { get; set; }
}

/// <summary>Serbest etiket: "polisiye", "ödev", "imzalı". Bir esere birden çok etiket verilebilir.</summary>
public class Tag
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string NameKey { get; set; }
}

public class WorkTag
{
    public int WorkId { get; set; }
    public Work? Work { get; set; }
    public int TagId { get; set; }
    public Tag? Tag { get; set; }
}

public class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>Lucide ikon adı (emoji değil).</summary>
    public string Icon { get; set; } = "book";
    public int SortOrder { get; set; }
}

public enum MetadataSource { Manual = 0, OpenLibrary = 1, GoogleBooks = 2 }

/// <summary>Bir baskı: yayınevi, yıl, ISBN. Fiziksel kopyalar ve dijital dosyalar baskıya bağlıdır.</summary>
public class Edition
{
    public int Id { get; set; }
    public int WorkId { get; set; }
    public Work? Work { get; set; }
    public string? Isbn13 { get; set; }
    public string? Isbn10 { get; set; }
    public string? Publisher { get; set; }
    public int? PublishedYear { get; set; }
    public int? PageCount { get; set; }
    /// <summary>Veri klasörüne göre göreli yol.</summary>
    public string? CoverPath { get; set; }
    public MetadataSource MetadataSource { get; set; }

    public List<Copy> Copies { get; set; } = [];
    public List<DigitalFile> Files { get; set; } = [];
}

public enum CopyStatus { Available = 0, OnLoan = 1, OnHold = 2, Lost = 3, Damaged = 4, Withdrawn = 5 }

/// <summary>Raftaki tek bir fiziksel kopya. Ödünç kopyaya verilir.</summary>
public class Copy
{
    public int Id { get; set; }
    public int EditionId { get; set; }
    public Edition? Edition { get; set; }
    public required string Barcode { get; set; }
    public string? Location { get; set; }
    public CopyStatus Status { get; set; }
    public DateTimeOffset? AcquiredAt { get; set; }
    public string? Note { get; set; }
}

public enum FileFormat { Epub = 0, Pdf = 1, Cbz = 2, Fb2 = 3, Fbz = 4, Mobi = 5 }

/// <summary>Biçimlerin dosya uzantısı ve MIME türü (sunum, OPDS, indirme için tek yer).</summary>
public static class FileFormats
{
    public static string Extension(FileFormat f) => f switch
    {
        FileFormat.Pdf => ".pdf", FileFormat.Cbz => ".cbz", FileFormat.Fb2 => ".fb2", FileFormat.Fbz => ".fb2.zip",
        FileFormat.Mobi => ".azw3", _ => ".epub"
    };

    public static string MimeType(FileFormat f) => f switch
    {
        FileFormat.Pdf => "application/pdf", FileFormat.Cbz => "application/vnd.comicbook+zip",
        FileFormat.Fb2 => "application/x-fictionbook+xml", FileFormat.Fbz => "application/x-zip-compressed-fb2",
        FileFormat.Mobi => "application/x-mobipocket-ebook", _ => "application/epub+zip"
    };
}

public class DigitalFile
{
    public int Id { get; set; }
    public int EditionId { get; set; }
    public Edition? Edition { get; set; }
    public FileFormat Format { get; set; }
    public required string RelativePath { get; set; }
    public long SizeBytes { get; set; }
    public required string Sha256 { get; set; }
    /// <summary>KOReader'ın "kısmi MD5" belge kimliği; KOReader eşitlemesinde dosyayı bulmak için.</summary>
    public string? PartialMd5 { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}
