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
    string? CoverUrl = null,
    string? Series = null,
    decimal? SeriesIndex = null,
    IReadOnlyList<string>? Tags = null);

public sealed record CreateBookResult(int WorkId, int EditionId, IReadOnlyList<string> Barcodes, bool AddedToExisting);

public sealed record WorkUpdate(
    string Title,
    string? Subtitle,
    IReadOnlyList<string> Authors,
    int CategoryId,
    string? Description,
    string Language,
    int? FirstPublishedYear,
    int EditionId,
    string? Isbn,
    string? Publisher,
    int? PublishedYear,
    int? PageCount,
    string? Series = null,
    decimal? SeriesIndex = null,
    IReadOnlyList<string>? Tags = null);

/// <summary>Seçili kitaplara toplu değişiklik. Boş alanlara dokunulmaz.</summary>
public sealed record BulkWorkUpdate(
    IReadOnlyList<int> WorkIds,
    int? CategoryId = null,
    IReadOnlyList<string>? AddTags = null,
    IReadOnlyList<string>? RemoveTags = null,
    string? Series = null,
    string? Language = null);

public sealed record CopyUpdate(string? Location, CopyStatus Status, string? Note);

/// <summary>İş kuralına takılan istek (ör. ödünçteki kopyayı silmek). Uç noktada 409 olur.</summary>
public sealed class CatalogConflictException(string message) : Exception(message);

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

        await ApplySeriesAsync(work, input.Series, input.SeriesIndex, ct);
        await ApplyTagsAsync(work, input.Tags ?? [], ct);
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

    /// <summary>Eser ve bir baskısının bilgilerini günceller; yazar listesi baştan kurulur.</summary>
    public async Task UpdateAsync(int workId, WorkUpdate input, CancellationToken ct = default)
    {
        var work = await db.Works
            .Include(w => w.Authors).ThenInclude(a => a.Author)
            .Include(w => w.Editions)
            .Include(w => w.Series)
            .Include(w => w.Tags).ThenInclude(t => t.Tag)
            .FirstOrDefaultAsync(w => w.Id == workId, ct)
            ?? throw new KeyNotFoundException();

        var errors = new Dictionary<string, string[]>();
        var isbn = Isbn.Normalize(input.Isbn);
        if (!string.IsNullOrWhiteSpace(input.Isbn) && isbn is null) errors["isbn"] = ["ISBN geçersiz."];
        if (string.IsNullOrWhiteSpace(input.Title)) errors["title"] = ["Kitap adı gerekli."];
        if (!await db.Categories.AnyAsync(c => c.Id == input.CategoryId, ct)) errors["categoryId"] = ["Kategori bulunamadı."];
        var edition = work.Editions.FirstOrDefault(e => e.Id == input.EditionId);
        if (edition is null) errors["editionId"] = ["Baskı bu esere ait değil."];
        if (isbn is not null && await db.Editions.AnyAsync(e => e.Isbn13 == isbn && e.Id != input.EditionId, ct))
            errors["isbn"] = ["Bu ISBN başka bir baskıda kayıtlı."];
        if (errors.Count > 0) throw new CatalogValidationException(errors);

        work.Title = input.Title.Trim();
        work.Subtitle = Clean(input.Subtitle);
        work.CategoryId = input.CategoryId;
        work.Description = Clean(input.Description);
        work.Language = string.IsNullOrWhiteSpace(input.Language) ? "tr" : input.Language.Trim();
        work.FirstPublishedYear = input.FirstPublishedYear;
        work.UpdatedAt = clock.GetUtcNow();

        var names = input.Authors.Select(a => a.Trim()).Where(a => a.Length > 0).Distinct().ToList();
        work.Authors.Clear();
        var position = 0;
        foreach (var name in names)
        {
            var author = await db.Authors.FirstOrDefaultAsync(a => a.Name == name, ct)
                         ?? db.Authors.Local.FirstOrDefault(a => a.Name == name)
                         ?? new Author { Name = name, SortName = SortNameOf(name) };
            work.Authors.Add(new WorkAuthor { Author = author, Role = AuthorRole.Author, Position = position++ });
        }
        await ApplySeriesAsync(work, input.Series, input.SeriesIndex, ct);
        if (input.Tags is not null) await ApplyTagsAsync(work, input.Tags, ct);
        work.RefreshSearchText();

        edition!.Isbn13 = isbn;
        edition.Publisher = Clean(input.Publisher);
        edition.PublishedYear = input.PublishedYear;
        edition.PageCount = input.PageCount;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Seçili kitaplara toplu kategori, etiket, seri ya da dil. Değişen kitap sayısını döner.</summary>
    public async Task<int> BulkUpdateAsync(BulkWorkUpdate input, CancellationToken ct = default)
    {
        if (input.WorkIds.Count is 0 or > 1000)
            throw new CatalogValidationException(new Dictionary<string, string[]> { ["workIds"] = ["1–1000 kitap seçilmeli."] });
        if (input.CategoryId is { } cat && !await db.Categories.AnyAsync(c => c.Id == cat, ct))
            throw new CatalogValidationException(new Dictionary<string, string[]> { ["categoryId"] = ["Kategori bulunamadı."] });
        var works = await db.Works
            .Include(w => w.Authors).ThenInclude(a => a.Author)
            .Include(w => w.Series)
            .Include(w => w.Tags).ThenInclude(t => t.Tag)
            .Where(w => input.WorkIds.Contains(w.Id)).ToListAsync(ct);

        Series? targetSeries = null;
        if (Clean(input.Series) is { } sName)
        {
            if (sName.Length > 300) sName = sName[..300];
            var sKey = TextFold.Fold(sName);
            targetSeries = await db.Series.FirstOrDefaultAsync(s => s.NameKey == sKey, ct)
                           ?? db.Series.Local.FirstOrDefault(s => s.NameKey == sKey)
                           ?? new Series { Name = sName, NameKey = sKey };
        }

        var wantedAdd = new Dictionary<string, string>();
        foreach (var raw in input.AddTags ?? [])
        {
            var n = raw.Trim().TrimStart('#');
            if (n.Length == 0) continue;
            if (n.Length > 60) n = n[..60];
            var key = TextFold.Fold(n);
            if (key.Length > 0) wantedAdd.TryAdd(key, n);
        }

        var tagLookup = new Dictionary<string, Tag>();
        if (wantedAdd.Count > 0)
        {
            var addKeys = wantedAdd.Keys.ToList();
            var existingTags = await db.Tags.Where(t => addKeys.Contains(t.NameKey)).ToDictionaryAsync(t => t.NameKey, ct);
            foreach (var (key, name) in wantedAdd)
            {
                tagLookup[key] = existingTags.GetValueOrDefault(key)
                                 ?? db.Tags.Local.FirstOrDefault(t => t.NameKey == key)
                                 ?? new Tag { Name = name, NameKey = key };
            }
        }

        var now = clock.GetUtcNow();
        var removeKeys = (input.RemoveTags ?? []).Select(TextFold.Fold).ToHashSet();
        foreach (var work in works)
        {
            if (input.CategoryId is { } c) work.CategoryId = c;
            if (!string.IsNullOrWhiteSpace(input.Language)) work.Language = input.Language.Trim();
            if (targetSeries is not null) work.Series = targetSeries;
            if (removeKeys.Count > 0)
                work.Tags.RemoveAll(t => t.Tag is null || removeKeys.Contains(t.Tag.NameKey));
            if (tagLookup.Count > 0)
            {
                var present = work.Tags.Where(t => t.Tag is not null).Select(t => t.Tag!.NameKey).ToHashSet();
                foreach (var (key, tag) in tagLookup)
                {
                    if (work.Tags.Count >= 30) break;
                    if (present.Add(key)) work.Tags.Add(new WorkTag { Work = work, Tag = tag });
                }
            }
            work.RefreshSearchText();
            work.UpdatedAt = now;
        }
        await db.SaveChangesAsync(ct);
        return works.Count;
    }

    private async Task ApplySeriesAsync(Work work, string? name, decimal? index, CancellationToken ct)
    {
        name = Clean(name);
        if (name is null) { work.SeriesId = null; work.Series = null; work.SeriesIndex = null; return; }
        if (name.Length > 300) name = name[..300];
        var key = TextFold.Fold(name);
        var series = await db.Series.FirstOrDefaultAsync(s => s.NameKey == key, ct)
                     ?? db.Series.Local.FirstOrDefault(s => s.NameKey == key)
                     ?? new Series { Name = name, NameKey = key };
        work.Series = series;
        work.SeriesIndex = index is >= 0 and < 10000 ? index : null;
    }

    /// <summary>Etiket listesini baştan kurar; aynı etiketin farklı yazılışları ("Polisiye", "polisiye") birleşir.</summary>
    private async Task ApplyTagsAsync(Work work, IReadOnlyList<string> names, CancellationToken ct)
    {
        var wanted = new Dictionary<string, string>();
        foreach (var raw in names)
        {
            var n = raw.Trim().TrimStart('#');
            if (n.Length == 0) continue;
            if (n.Length > 60) n = n[..60];
            var key = TextFold.Fold(n);
            if (key.Length > 0 && wanted.Count < 30) wanted.TryAdd(key, n);
        }
        work.Tags.RemoveAll(t => t.Tag is null || !wanted.ContainsKey(t.Tag.NameKey));
        foreach (var (key, name) in wanted)
        {
            if (work.Tags.Any(t => t.Tag!.NameKey == key)) continue;
            var tag = await db.Tags.FirstOrDefaultAsync(t => t.NameKey == key, ct)
                      ?? db.Tags.Local.FirstOrDefault(t => t.NameKey == key)
                      ?? new Tag { Name = name, NameKey = key };
            work.Tags.Add(new WorkTag { Work = work, Tag = tag });
        }
    }

    /// <summary>
    /// Eseri bütün baskı, kopya ve dosyalarıyla siler. Ödünçte kopyası varsa reddedilir;
    /// geçmiş ödünç kaydı olan eser silinmez, kopyaları "kayıttan düşüldü" yapılmalıdır.
    /// Silinen dijital dosyaların göreli yolları döner (diskten silmek çağıranın işi).
    /// </summary>
    public async Task<IReadOnlyList<(string Path, string Sha256)>> DeleteAsync(int workId, CancellationToken ct = default)
    {
        var work = await db.Works
            .Include(w => w.Editions).ThenInclude(e => e.Copies)
            .Include(w => w.Editions).ThenInclude(e => e.Files)
            .FirstOrDefaultAsync(w => w.Id == workId, ct)
            ?? throw new KeyNotFoundException();

        var copyIds = work.Editions.SelectMany(e => e.Copies).Select(c => c.Id).ToList();
        if (await db.Loans.AnyAsync(l => copyIds.Contains(l.CopyId) && l.ReturnedAt == null, ct))
            throw new CatalogConflictException("Ödünçteki kopyası olan kitap silinemez.");
        if (await db.Loans.AnyAsync(l => copyIds.Contains(l.CopyId), ct))
            throw new CatalogConflictException("Bu kitabın ödünç geçmişi var; silmek yerine kopyalarını kayıttan düşün.");

        var files = work.Editions.SelectMany(e => e.Files).ToList();
        var fileIds = files.Select(f => f.Id).ToList();
        db.ReadingProgress.RemoveRange(db.ReadingProgress.Where(p => fileIds.Contains(p.DigitalFileId)));
        db.Copies.RemoveRange(work.Editions.SelectMany(e => e.Copies));
        db.DigitalFiles.RemoveRange(files);
        db.Editions.RemoveRange(work.Editions);
        db.Works.Remove(work);
        await db.SaveChangesAsync(ct);
        return files.Select(f => (f.RelativePath, f.Sha256)).ToList();
    }

    public async Task<IReadOnlyList<string>> AddCopiesAsync(int editionId, int count, string? location, CancellationToken ct = default)
    {
        if (count is < 1 or > 200) throw new CatalogValidationException(new Dictionary<string, string[]> { ["count"] = ["Kopya sayısı 1–200 arasında olmalı."] });
        var edition = await db.Editions.FirstOrDefaultAsync(e => e.Id == editionId, ct) ?? throw new KeyNotFoundException();
        var codes = await AddCopiesAsync(edition, count, location, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        return codes;
    }

    /// <summary>Raf, not ve durum. Ödünçteki kopyanın durumu buradan değiştirilemez (iade masadan yapılır).</summary>
    public async Task UpdateCopyAsync(int copyId, CopyUpdate input, CancellationToken ct = default)
    {
        var copy = await db.Copies.FirstOrDefaultAsync(c => c.Id == copyId, ct) ?? throw new KeyNotFoundException();
        var onLoan = await db.Loans.AnyAsync(l => l.CopyId == copyId && l.ReturnedAt == null, ct);
        if (input.Status != copy.Status)
        {
            if (onLoan) throw new CatalogConflictException("Ödünçteki kopyanın durumu değiştirilemez; önce iade alın.");
            if (input.Status is CopyStatus.OnLoan or CopyStatus.OnHold)
                throw new CatalogConflictException("Bu durum ödünç ve ayırtma işlemleriyle verilir.");
        }
        copy.Status = input.Status;
        copy.Location = Clean(input.Location);
        copy.Note = Clean(input.Note);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Hiç ödünç verilmemiş kopya silinir; geçmişi olan kopya silinmez, kayıttan düşülür.</summary>
    public async Task<bool> DeleteCopyAsync(int copyId, CancellationToken ct = default)
    {
        var copy = await db.Copies.FirstOrDefaultAsync(c => c.Id == copyId, ct) ?? throw new KeyNotFoundException();
        if (await db.Loans.AnyAsync(l => l.CopyId == copyId && l.ReturnedAt == null, ct))
            throw new CatalogConflictException("Ödünçteki kopya silinemez.");
        if (await db.Loans.AnyAsync(l => l.CopyId == copyId, ct))
        {
            copy.Status = CopyStatus.Withdrawn;
            await db.SaveChangesAsync(ct);
            return false;
        }
        db.Copies.Remove(copy);
        await db.SaveChangesAsync(ct);
        return true;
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
