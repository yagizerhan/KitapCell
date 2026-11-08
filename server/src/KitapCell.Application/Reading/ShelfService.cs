using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application.Reading;

public sealed record ShelfInput(ReadingStatus Status, int? Rating, string? Review);

public sealed class ShelfException(string message) : Exception(message);

/// <summary>
/// Kişisel kitaplık: okuma durumu, puan ve yorum. Puan değişince eserin ortalaması yeniden hesaplanır.
/// </summary>
public sealed class ShelfService(IAppDbContext db, TimeProvider clock)
{
    public const int MaxReviewLength = 4000;

    public async Task<UserBook> SetAsync(int userId, int workId, ShelfInput input, CancellationToken ct = default)
    {
        if (input.Rating is < 1 or > 5) throw new ShelfException("Puan 1 ile 5 arasında olmalı.");
        if (input.Review?.Length > MaxReviewLength) throw new ShelfException($"Yorum en fazla {MaxReviewLength} karakter olabilir.");
        if (!await db.Works.AnyAsync(w => w.Id == workId, ct)) throw new KeyNotFoundException();

        var now = clock.GetUtcNow();
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
        if (row is null)
        {
            row = new UserBook { UserId = userId, WorkId = workId };
            db.UserBooks.Add(row);
        }
        var ratingChanged = row.Rating != input.Rating;
        Apply(row, input.Status, now);
        row.Rating = input.Rating;
        row.Review = string.IsNullOrWhiteSpace(input.Review) ? null : input.Review.Trim();
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        if (ratingChanged) await RecomputeRatingAsync(workId, ct);
        return row;
    }

    public async Task RemoveAsync(int userId, int workId, CancellationToken ct = default)
    {
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
        if (row is null) return;
        var hadRating = row.Rating is not null;
        db.UserBooks.Remove(row);
        await db.SaveChangesAsync(ct);
        if (hadRating) await RecomputeRatingAsync(workId, ct);
    }

    /// <summary>
    /// E-kitap okundukça çağrılır: kayıt yoksa "okuyorum" açılır, bitince "okudum" olur.
    /// Kullanıcının elle seçtiği "bıraktım" durumuna dokunulmaz.
    /// </summary>
    public async Task TouchFromReadingAsync(int userId, int workId, bool finished, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
        if (row is null)
        {
            row = new UserBook { UserId = userId, WorkId = workId };
            db.UserBooks.Add(row);
            Apply(row, finished ? ReadingStatus.Read : ReadingStatus.Reading, now);
        }
        else if (row.Status == ReadingStatus.WantToRead || (finished && row.Status == ReadingStatus.Reading))
            Apply(row, finished ? ReadingStatus.Read : ReadingStatus.Reading, now);
        else return;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(UserBook row, ReadingStatus status, DateTimeOffset now)
    {
        if (status == ReadingStatus.Reading) row.StartedAt ??= now;
        if (status == ReadingStatus.Read) { row.StartedAt ??= now; row.FinishedAt ??= now; }
        if (status is ReadingStatus.WantToRead) { row.StartedAt = null; row.FinishedAt = null; }
        if (status is ReadingStatus.Reading) row.FinishedAt = null;
        row.Status = status;
    }

    private async Task RecomputeRatingAsync(int workId, CancellationToken ct)
    {
        var ratings = await db.UserBooks.Where(x => x.WorkId == workId && x.Rating != null).Select(x => x.Rating!.Value).ToListAsync(ct);
        var work = await db.Works.FirstAsync(w => w.Id == workId, ct);
        work.RatingCount = ratings.Count;
        work.RatingAvg = ratings.Count == 0 ? 0 : Math.Round(ratings.Average(), 2);
        await db.SaveChangesAsync(ct);
    }
}
