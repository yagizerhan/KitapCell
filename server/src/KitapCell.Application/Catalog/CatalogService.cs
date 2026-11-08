using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application.Catalog;

public sealed record NewBook(
    string Title,
    string? Subtitle,
    IReadOnlyList<string> Authors,
    int CategoryId,
    string? Description,
    string Language,
    int? FirstPublishedYear,
    string? Isbn,
    string? Publisher,
    int? PublishedYear,
    int? PageCount,
    int Copies,
    string? Location,
    MetadataSource Source = MetadataSource.Manual,
    string? CoverUrl = null);

public sealed record CreateBookResult(int WorkId, int EditionId, IReadOnlyList<string> Barcodes, bool AddedToExisting);

public sealed class CatalogValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("Kitap bilgileri geçersiz.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class CatalogService(IAppDbContext db, TimeProvider clock, ICoverStore? covers = null)
{
    public const string BarcodePrefix = "KC-";

    /// <summary>
    /// Kitap ekler. Aynı ISBN'li baskı zaten varsa yeni eser açmaz, o baskıya kopya ekler.
    /// </summary>
    public async Task<CreateBookResult> CreateAsync(NewBook input, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string[]>();
        var isbn = Isbn.Normalize(input.Isbn);
        if (!string.IsNullOrWhiteSpace(input.Isbn) && isbn is null) errors["isbn"] = ["ISBN geçersiz."];
        if (string.IsNullOrWhiteSpace(input.Title)) errors["title"] = ["Kitap adı gerekli."];
        if (input.Copies is < 0 or > 200) errors["copies"] = ["Kopya sayısı 0–200 arasında olmalı."];
        if (!await db.Categories.AnyAsync(c => c.Id == input.CategoryId, ct)) errors["categoryId"] = ["Kategori bulunamadı."];
        if (errors.Count > 0) throw new CatalogValidationException(errors);

        var now = clock.GetUtcNow();

        if (isbn is not null)
        {
            var existing = await db.Editions.FirstOrDefaultAsync(e => e.Isbn13 == isbn, ct);
            if (existing is not null)
            {
                var added = await AddCopiesAsync(existing, input.Copies, input.Location, now, ct);
                await db.SaveChangesAsync(ct);
                return new CreateBookResult(existing.WorkId, existing.Id, added, AddedToExisting: true);
            }
        }

        var work = new Work
        {
            Title = input.Title.Trim(),
            Subtitle = Clean(input.Subtitle),
            CategoryId = input.CategoryId,
            Description = Clean(input.Description),
            Language = string.IsNullOrWhiteSpace(input.Language) ? "tr" : input.Language.Trim(),
            FirstPublishedYear = input.FirstPublishedYear ?? input.PublishedYear,
            CreatedAt = now,
            UpdatedAt = now
        };

        var position = 0;
        foreach (var name in input.Authors.Select(a => a.Trim()).Where(a => a.Length > 0).Distinct())
        {
            var author = await db.Authors.FirstOrDefaultAsync(a => a.Name == name, ct)
                         ?? db.Authors.Local.FirstOrDefault(a => a.Name == name)
                         ?? new Author { Name = name, SortName = SortNameOf(name) };
            work.Authors.Add(new WorkAuthor { Author = author, Role = AuthorRole.Author, Position = position++ });
        }

        work.RefreshSearchText();

        var edition = new Edition
        {
            Isbn13 = isbn,
            Publisher = Clean(input.Publisher),
            PublishedYear = input.PublishedYear,
            PageCount = input.PageCount,
            MetadataSource = input.Source
        };
        work.Editions.Add(edition);
        db.Works.Add(work);

        var barcodes = await AddCopiesAsync(edition, input.Copies, input.Location, now, ct);
        await db.SaveChangesAsync(ct);

        // Kapak en iyi çaba ile: inmezse kitap otomatik kapakla kalır.
        if (covers is not null && !string.IsNullOrWhiteSpace(input.CoverUrl))
        {
            edition.CoverPath = await covers.DownloadAsync(edition.Id, input.CoverUrl, ct);
            if (edition.CoverPath is not null) await db.SaveChangesAsync(ct);
        }

        return new CreateBookResult(work.Id, edition.Id, barcodes, AddedToExisting: false);
    }

    private async Task<List<string>> AddCopiesAsync(Edition edition, int count, string? location, DateTimeOffset now, CancellationToken ct)
    {
        var next = await NextBarcodeNumberAsync(ct);
        var codes = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var code = $"{BarcodePrefix}{next++:00000}";
            edition.Copies.Add(new Copy { Barcode = code, Location = Clean(location), Status = CopyStatus.Available, AcquiredAt = now });
            codes.Add(code);
        }
        return codes;
    }

    private async Task<int> NextBarcodeNumberAsync(CancellationToken ct)
    {
        var codes = await db.Copies.Where(c => c.Barcode.StartsWith(BarcodePrefix)).Select(c => c.Barcode).ToListAsync(ct);
        var max = codes
            .Select(c => int.TryParse(c[BarcodePrefix.Length..], out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max();
        return max + 1;
    }

    /// <summary>"Sabahattin Ali" → "Ali, Sabahattin" (alfabetik sıralama için).</summary>
    public static string SortNameOf(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? name : $"{parts[^1]}, {string.Join(' ', parts[..^1])}";
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
