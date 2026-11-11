using KitapCell.Application.Catalog;
using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application.Reading;

/// <summary>
/// Goodreads / StoryGraph / başka bir uygulamadan gelen tek satır. CSV'yi tarayıcı ayrıştırıp bu biçime çevirir
/// (sütun adları uygulamaya göre değişir); sunucu sadece eşleştirir ve kaydeder.
/// </summary>
/// <param name="Rating">0,5–5 yıldız; 0 ya da boş = puansız.</param>
/// <param name="Lists">Goodreads'teki özel raflar ("yaz-tatili") → kullanıcının listeleri.</param>
public sealed record ImportRow(
    string Title,
    IReadOnlyList<string>? Authors,
    string? Isbn,
    ReadingStatus Status,
    double? Rating,
    string? Review,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    int ReadCount = 0,
    IReadOnlyList<string>? Lists = null,
    string? Publisher = null,
    int? Year = null,
    int? Pages = null);

public sealed record ImportResult(int Matched, int Created, int Skipped, IReadOnlyList<string> SkippedTitles);

public sealed class LibraryImportService(IAppDbContext db, CatalogService catalog, ShelfService shelf, TimeProvider clock)
{
    public const int MaxRows = 5000;

    /// <param name="createMissing">Katalogda olmayan kitaplar eklensin mi (kopyasız; kişisel profil ya da katalog izni)</param>
    public async Task<ImportResult> ImportAsync(int userId, IReadOnlyList<ImportRow> rows, bool createMissing, CancellationToken ct = default)
    {
        if (rows.Count > MaxRows) throw new ShelfException($"Bir seferde en fazla {MaxRows} satır aktarılabilir.");
        shelf.SuppressActivity = true;
        var categoryId = await db.Categories.OrderBy(c => c.Name == "Genel" ? 0 : 1).ThenBy(c => c.SortOrder)
            .Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
        int matched = 0, created = 0;
        var skipped = new List<string>();
        var lists = await db.BookLists.Where(l => l.UserId == userId).ToListAsync(ct);
        var now = clock.GetUtcNow();

        foreach (var row in rows)
        {
            var title = row.Title?.Trim() ?? "";
            if (title.Length == 0) continue;
            var workId = await FindAsync(row, ct);
            if (workId is null && createMissing && categoryId is not null)
            {
                try
                {
                    var result = await catalog.CreateAsync(new NewBook(title, null, row.Authors ?? [], categoryId.Value, null, "tr",
                        row.Year, Isbn.Normalize(row.Isbn) is null ? null : row.Isbn, row.Publisher, row.Year,
                        row.Pages is > 0 and < 100000 ? row.Pages : null, 0, null), ct);
                    workId = result.WorkId;
                    created++;
                }
                catch (CatalogValidationException) { workId = null; }
            }
            if (workId is null) { skipped.Add(title); continue; }
            matched++;

            // Durum + puan + yorum. Var olan kayıt üzerine yazılır ama boş gelen yorum eskisini silmez.
            var existing = await db.UserBooks.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
            double? rating = row.Rating is > 0 ? Math.Round(Math.Clamp(row.Rating.Value, 0.5, 5) * 2) / 2 : ShelfService.ToStars(existing?.Rating);
            var hasReads = await db.ReadThroughs.AnyAsync(r => r.UserId == userId && r.WorkId == workId, ct);
            if (!hasReads && (row.FinishedAt is not null || row.StartedAt is not null || row.Status == ReadingStatus.Read))
            {
                // Bitmiş okumalar tarihleriyle eklenir; Goodreads "okundu" deyip tarih vermeyebilir.
                var times = Math.Clamp(row.ReadCount, 1, 50);
                for (var i = 0; i < times; i++)
                {
                    var last = i == times - 1;
                    await shelf.AddReadAsync(userId, workId.Value, new ReadThroughInput(
                        last ? row.StartedAt : null,
                        row.Status == ReadingStatus.Reading && last ? null : (last ? row.FinishedAt : null),
                        Abandoned: row.Status == ReadingStatus.Abandoned && last), ct);
                }
            }
            await shelf.SetAsync(userId, workId.Value, new ShelfInput(
                row.Status, rating, string.IsNullOrWhiteSpace(row.Review) ? existing?.Review : row.Review.Trim()[..Math.Min(row.Review.Trim().Length, ShelfService.MaxReviewLength)],
                existing?.IsPrivate ?? false, existing?.HasSpoilers ?? false), ct);

            foreach (var name in (row.Lists ?? []).Select(n => n.Trim()).Where(n => n.Length is > 0 and <= 120).Distinct())
            {
                var list = lists.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.CurrentCultureIgnoreCase));
                if (list is null)
                {
                    list = new BookList { UserId = userId, Name = name, CreatedAt = now, UpdatedAt = now };
                    db.BookLists.Add(list);
                    lists.Add(list);
                    await db.SaveChangesAsync(ct);
                }
                if (!await db.BookListItems.AnyAsync(i => i.BookListId == list.Id && i.WorkId == workId, ct))
                {
                    var pos = await db.BookListItems.Where(i => i.BookListId == list.Id).Select(i => (int?)i.Position).MaxAsync(ct) ?? 0;
                    db.BookListItems.Add(new BookListItem { BookListId = list.Id, WorkId = workId.Value, Position = pos + 1, AddedAt = now });
                    await db.SaveChangesAsync(ct);
                }
            }
        }
        return new ImportResult(matched, created, skipped.Count, skipped.Take(200).ToList());
    }

    /// <summary>Önce ISBN, sonra Türkçe katlanmış ad + ilk yazarın soyadı.</summary>
    private async Task<int?> FindAsync(ImportRow row, CancellationToken ct)
    {
        var isbn = Isbn.Normalize(row.Isbn);
        if (isbn is not null)
        {
            var byIsbn = await db.Editions.Where(e => e.Isbn13 == isbn).Select(e => (int?)e.WorkId).FirstOrDefaultAsync(ct);
            if (byIsbn is not null) return byIsbn;
        }
        var titleKey = TextFold.Fold(row.Title);
        if (titleKey.Length == 0) return null;
        var candidates = await db.Works.Where(w => w.SearchText.StartsWith(titleKey))
            .Select(w => new { w.Id, w.Title, Authors = w.Authors.Select(a => a.Author!.Name).ToList() })
            .Take(20).ToListAsync(ct);
        var author = row.Authors?.FirstOrDefault();
        var authorKey = author is null ? null : TextFold.Fold(author).Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return candidates
            .Where(c => TextFold.Fold(c.Title) == titleKey)
            .Where(c => authorKey is null || c.Authors.Count == 0 || c.Authors.Any(a => TextFold.Fold(a).Contains(authorKey)))
            .Select(c => (int?)c.Id).FirstOrDefault();
    }
}
