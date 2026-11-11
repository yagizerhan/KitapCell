using KitapCell.Application.Catalog;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure.Ebooks;

public enum EbookImportStatus { Created, Attached, Duplicate, Failed }

public sealed record EbookImportResult(string FileName, EbookImportStatus Status, int? WorkId, string? Title, string? Message);

/// <summary>
/// E-kitap dosyasından kitap: içindeki bilgilerle (ad, yazar, seri, konu, kapak) katalogda eşleşen kitaba eklenir
/// (önce ISBN, sonra ad + yazar), yoksa yeni kitap açılır. Aynı dosya ikinci kez eklenmez.
/// </summary>
public sealed class EbookImportService(KitapCellDbContext db, FileStore files, CatalogService catalog, ICoverStore covers,
    TimeProvider clock, ILogger<EbookImportService> log)
{
    public async Task<EbookImportResult> ImportAsync(Stream content, string fileName, CancellationToken ct = default)
    {
        StoredFile stored;
        try { stored = await files.SaveAsync(content, ct); }
        catch (InvalidDataException ex) { return new(fileName, EbookImportStatus.Failed, null, null, ex.Message); }

        var existing = await db.DigitalFiles.AsNoTracking().Where(f => f.Sha256 == stored.Sha256)
            .Select(f => new { f.Edition!.WorkId, f.Edition.Work!.Title }).FirstOrDefaultAsync(ct);
        if (existing is not null)
            return new(fileName, EbookImportStatus.Duplicate, existing.WorkId, existing.Title, "Bu dosya zaten kütüphanede.");

        var full = files.Resolve(stored.RelativePath)!;
        var meta = EbookMetadataReader.Read(full, stored.Format, fileName);
        try
        {
            var (editionId, workId, status) = await FindOrCreateAsync(meta, ct);
            var edition = await db.Editions.FirstAsync(e => e.Id == editionId, ct);
            if (edition.CoverPath is null && meta.Cover is not null)
            {
                try { edition.CoverPath = await covers.SaveAsync(editionId, new MemoryStream(meta.Cover.Bytes), meta.Cover.ContentType, ct); }
                catch (InvalidDataException) { /* kapaksız kalır */ }
            }
            db.DigitalFiles.Add(new DigitalFile
            {
                EditionId = editionId, Format = stored.Format, RelativePath = stored.RelativePath, SizeBytes = stored.SizeBytes,
                Sha256 = stored.Sha256, AddedAt = clock.GetUtcNow(), PartialMd5 = FileStore.PartialMd5(full)
            });
            await db.SaveChangesAsync(ct);
            var title = await db.Works.Where(w => w.Id == workId).Select(w => w.Title).FirstAsync(ct);
            return new(fileName, status, workId, title, null);
        }
        catch (CatalogValidationException ex)
        {
            if (!await db.DigitalFiles.AnyAsync(f => f.Sha256 == stored.Sha256, ct)) files.DeleteIfExists(stored.RelativePath);
            return new(fileName, EbookImportStatus.Failed, null, meta.Title, string.Join(" ", ex.Errors.Values.SelectMany(v => v)));
        }
    }

    private async Task<(int EditionId, int WorkId, EbookImportStatus Status)> FindOrCreateAsync(EbookMetadata meta, CancellationToken ct)
    {
        if (meta.Isbn is not null && await db.Editions.Where(e => e.Isbn13 == meta.Isbn).Select(e => new { e.Id, e.WorkId }).FirstOrDefaultAsync(ct) is { } byIsbn)
            return (byIsbn.Id, byIsbn.WorkId, EbookImportStatus.Attached);

        var titleKey = TextFold.Fold(meta.Title);
        var authorKey = meta.Authors.FirstOrDefault() is { } a ? TextFold.Fold(a).Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() : null;
        if (titleKey.Length > 0)
        {
            var candidates = await db.Works.AsNoTracking().Where(w => w.SearchText.StartsWith(titleKey))
                .Select(w => new { w.Id, w.Title, w.AuthorNames, Edition = w.Editions.OrderBy(e => e.Id).Select(e => (int?)e.Id).FirstOrDefault() })
                .Take(20).ToListAsync(ct);
            var match = candidates.FirstOrDefault(c => TextFold.Fold(c.Title) == titleKey && c.Edition is not null
                && (authorKey is null || c.AuthorNames.Length == 0 || TextFold.Fold(c.AuthorNames).Contains(authorKey)));
            if (match is not null) return (match.Edition!.Value, match.Id, EbookImportStatus.Attached);
        }

        var categoryId = await db.Categories.OrderBy(c => c.Name == "Genel" ? 0 : 1).ThenBy(c => c.SortOrder).Select(c => c.Id).FirstAsync(ct);
        var language = meta.Language is { Length: >= 2 } l ? l[..2].ToLowerInvariant() : "tr";
        var created = await catalog.CreateAsync(new NewBook(
            meta.Title.Length > 500 ? meta.Title[..500] : meta.Title, null, meta.Authors, categoryId,
            meta.Description is { Length: > 4000 } d ? d[..4000] : meta.Description, language, meta.Year, meta.Isbn, meta.Publisher,
            meta.Year, null, 0, null, MetadataSource.Manual, null, meta.Series, meta.SeriesIndex, meta.Subjects), ct);
        log.LogInformation("E-kitaptan yeni kitap: {Title}", meta.Title);
        return (created.EditionId, created.WorkId, EbookImportStatus.Created);
    }
}

/// <summary>
/// İzlenen klasör: veri klasöründeki "ice-aktar" klasörüne konan e-kitaplar dakikada bir kataloğa eklenir.
/// Başarılı olan dosya silinir (kopyası kütüphanede), başarısız olan "ice-aktar/hatali" klasörüne taşınır.
/// Kopyalanması süren dosyaya dokunulmaz (son 15 sn içinde değişmişse bekler).
/// </summary>
public sealed class EbookFolderWatcher(IServiceScopeFactory scopes, DataDirectory dir, ILogger<EbookFolderWatcher> log) : BackgroundService
{
    private static readonly string[] Extensions = [".epub", ".pdf", ".mobi", ".azw3", ".azw", ".fb2", ".fbz", ".zip", ".cbz"];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await ScanAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "İçe aktarma klasörü taranamadı"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> ScanAsync(CancellationToken ct)
    {
        var candidates = Directory.EnumerateFiles(dir.Import)
            .Where(f => Extensions.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)) && !Path.GetFileName(f).StartsWith('.'))
            .Where(f => DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromSeconds(15))
            .Take(50).ToList();
        if (candidates.Count == 0) return 0;
        var done = 0;
        foreach (var path in candidates)
        {
            using var scope = scopes.CreateScope();
            var importer = scope.ServiceProvider.GetRequiredService<EbookImportService>();
            EbookImportResult result;
            try
            {
                await using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                    result = await importer.ImportAsync(fs, Path.GetFileName(path), ct);
            }
            catch (IOException) { continue; } // başka bir program hâlâ yazıyor
            if (result.Status == EbookImportStatus.Failed)
            {
                var failed = Path.Combine(dir.Import, "hatali");
                Directory.CreateDirectory(failed);
                File.Move(path, Path.Combine(failed, Path.GetFileName(path)), overwrite: true);
                log.LogWarning("İçe aktarılamadı: {File} ({Reason})", Path.GetFileName(path), result.Message);
            }
            else
            {
                File.Delete(path);
                done++;
                log.LogInformation("Klasörden eklendi: {File} → {Title} ({Status})", Path.GetFileName(path), result.Title, result.Status);
            }
        }
        return done;
    }
}
