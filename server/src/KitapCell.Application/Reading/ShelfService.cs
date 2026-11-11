using KitapCell.Application.Social;
using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application.Reading;

/// <param name="Rating">0,5 adımlarla 0,5–5 yıldız; boşsa puan yok.</param>
public sealed record ShelfInput(ReadingStatus Status, double? Rating, string? Review, bool IsPrivate = false, bool HasSpoilers = false);

/// <summary>Elle girilen ya da düzeltilen okuma. Tarihler gün olarak anlamlı; saat önemsiz.</summary>
public sealed record ReadThroughInput(DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, bool Abandoned = false,
    ReadFormat Format = ReadFormat.Paper, int? CurrentPage = null);

public sealed class ShelfException(string message) : Exception(message);

/// <summary>
/// Kişisel kitaplık: okuma durumu, puan, yorum ve okumalar (<see cref="ReadThrough"/>).
/// Durum değişince açık okuma açılır/kapanır; elle eklenen okumalar durumu ve son tarihleri günceller.
/// Puan değişince eserin ortalaması yeniden hesaplanır.
/// </summary>
public sealed class ShelfService(IAppDbContext db, TimeProvider clock, ActivityService? activity = null)
{
    public const int MaxReviewLength = 4000;

    /// <summary>İçe aktarmada yüzlerce "bitirdi" etkinliği akışa ve takipçilere düşmesin.</summary>
    public bool SuppressActivity { get; set; }

    private Task RecordAsync(int userId, int workId, ActivityService.ShelfSnapshot before, UserBook after, CancellationToken ct) =>
        activity is null || SuppressActivity ? Task.CompletedTask : activity.RecordShelfChangeAsync(userId, workId, before, after, ct);

    /// <summary>API'deki yıldız (0,5–5) → saklanan yarım yıldız birimi (1–10).</summary>
    public static int? ToHalfStars(double? stars)
    {
        if (stars is null) return null;
        var half = stars.Value * 2;
        if (half < 1 || half > 10 || Math.Abs(half - Math.Round(half)) > 0.001)
            throw new ShelfException("Puan 0,5 ile 5 arasında, yarım yıldız adımlarıyla olmalı.");
        return (int)Math.Round(half);
    }

    public static double? ToStars(int? halfStars) => halfStars / 2.0;

    public async Task<UserBook> SetAsync(int userId, int workId, ShelfInput input, CancellationToken ct = default)
    {
        var rating = ToHalfStars(input.Rating);
        if (input.Review?.Length > MaxReviewLength) throw new ShelfException($"Yorum en fazla {MaxReviewLength} karakter olabilir.");
        if (!await db.Works.AnyAsync(w => w.Id == workId, ct)) throw new KeyNotFoundException();

        var now = clock.GetUtcNow();
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
        var isNew = row is null;
        var before = new ActivityService.ShelfSnapshot(row?.Status, row?.Rating, row?.Review, row?.IsPrivate ?? false);
        if (row is null)
        {
            row = new UserBook { UserId = userId, WorkId = workId, Status = input.Status };
            db.UserBooks.Add(row);
        }
        var ratingChanged = row.Rating != rating;
        if (isNew || row.Status != input.Status) await ApplyStatusAsync(row, input.Status, now, ReadFormat.Paper, ct);
        row.Rating = rating;
        row.Review = string.IsNullOrWhiteSpace(input.Review) ? null : input.Review.Trim();
        row.IsPrivate = input.IsPrivate;
        row.HasSpoilers = input.HasSpoilers;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await SyncDatesAsync(row, ct);
        if (ratingChanged) await RecomputeRatingAsync(workId, ct);
        await RecordAsync(userId, workId, before, row, ct);
        return row;
    }

    public async Task RemoveAsync(int userId, int workId, CancellationToken ct = default)
    {
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
        if (row is null) return;
        var hadRating = row.Rating is not null;
        db.UserBooks.Remove(row);
        db.ReadThroughs.RemoveRange(db.ReadThroughs.Where(r => r.UserId == userId && r.WorkId == workId));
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
        var target = finished ? ReadingStatus.Read : ReadingStatus.Reading;
        var before = new ActivityService.ShelfSnapshot(row?.Status, row?.Rating, row?.Review, row?.IsPrivate ?? false);
        if (row is null)
        {
            row = new UserBook { UserId = userId, WorkId = workId, Status = target };
            db.UserBooks.Add(row);
        }
        else if (!(row.Status == ReadingStatus.WantToRead || (finished && row.Status == ReadingStatus.Reading)))
            return;
        await ApplyStatusAsync(row, target, now, ReadFormat.Ebook, ct);
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await SyncDatesAsync(row, ct);
        await RecordAsync(userId, workId, before, row, ct);
    }

    /// <summary>Kitabı yeniden okumaya başlar: yeni bir okuma açılır, durum "okuyorum" olur.</summary>
    public async Task<ReadThrough> StartRereadAsync(int userId, int workId, CancellationToken ct = default)
    {
        if (!await db.Works.AnyAsync(w => w.Id == workId, ct)) throw new KeyNotFoundException();
        var now = clock.GetUtcNow();
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
        if (row is null)
        {
            row = new UserBook { UserId = userId, WorkId = workId };
            db.UserBooks.Add(row);
        }
        var open = await db.ReadThroughs.FirstOrDefaultAsync(r => r.UserId == userId && r.WorkId == workId && r.FinishedAt == null && !r.Abandoned, ct);
        if (open is null)
        {
            open = new ReadThrough { UserId = userId, WorkId = workId, StartedAt = now, UpdatedAt = now };
            db.ReadThroughs.Add(open);
        }
        var before = new ActivityService.ShelfSnapshot(row.Status == ReadingStatus.Reading ? null : row.Status, row.Rating, row.Review, row.IsPrivate);
        row.Status = ReadingStatus.Reading;
        row.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await SyncDatesAsync(row, ct);
        await RecordAsync(userId, workId, before, row, ct);
        return open;
    }

    public async Task<ReadThrough> AddReadAsync(int userId, int workId, ReadThroughInput input, CancellationToken ct = default)
    {
        Validate(input);
        if (!await db.Works.AnyAsync(w => w.Id == workId, ct)) throw new KeyNotFoundException();
        var now = clock.GetUtcNow();
        var read = new ReadThrough { UserId = userId, WorkId = workId, UpdatedAt = now };
        Copy(input, read);
        db.ReadThroughs.Add(read);
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == workId, ct);
        if (row is null)
        {
            row = new UserBook { UserId = userId, WorkId = workId, UpdatedAt = now };
            db.UserBooks.Add(row);
        }
        await db.SaveChangesAsync(ct);
        await SyncFromReadsAsync(row, ct);
        return read;
    }

    public async Task<ReadThrough> UpdateReadAsync(int userId, int readId, ReadThroughInput input, CancellationToken ct = default)
    {
        Validate(input);
        var read = await db.ReadThroughs.FirstOrDefaultAsync(r => r.Id == readId && r.UserId == userId, ct) ?? throw new KeyNotFoundException();
        Copy(input, read);
        read.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == read.WorkId, ct);
        if (row is not null) await SyncFromReadsAsync(row, ct);
        return read;
    }

    public async Task DeleteReadAsync(int userId, int readId, CancellationToken ct = default)
    {
        var read = await db.ReadThroughs.FirstOrDefaultAsync(r => r.Id == readId && r.UserId == userId, ct) ?? throw new KeyNotFoundException();
        db.ReadThroughs.Remove(read);
        await db.SaveChangesAsync(ct);
        var row = await db.UserBooks.FirstOrDefaultAsync(x => x.UserId == userId && x.WorkId == read.WorkId, ct);
        if (row is not null) await SyncFromReadsAsync(row, ct);
    }

    private static void Validate(ReadThroughInput input)
    {
        if (input.StartedAt is { } s && input.FinishedAt is { } f && f < s)
            throw new ShelfException("Bitiş tarihi başlangıçtan önce olamaz.");
        if (input.CurrentPage is < 0 or > 100000) throw new ShelfException("Sayfa numarası geçersiz.");
    }

    private static void Copy(ReadThroughInput input, ReadThrough read)
    {
        read.StartedAt = input.StartedAt;
        read.FinishedAt = input.FinishedAt ?? (input.Abandoned ? read.FinishedAt : null);
        read.Abandoned = input.Abandoned;
        read.Format = input.Format;
        read.CurrentPage = input.CurrentPage;
    }

    /// <summary>Durum değişikliğini okumalara yansıtır.</summary>
    private async Task ApplyStatusAsync(UserBook row, ReadingStatus status, DateTimeOffset now, ReadFormat format, CancellationToken ct)
    {
        var open = row.UserId == 0 ? null : await db.ReadThroughs
            .Where(r => r.UserId == row.UserId && r.WorkId == row.WorkId && r.FinishedAt == null && !r.Abandoned)
            .OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct);
        switch (status)
        {
            case ReadingStatus.Reading when open is null:
                db.ReadThroughs.Add(new ReadThrough { UserId = row.UserId, WorkId = row.WorkId, StartedAt = now, Format = format, UpdatedAt = now });
                break;
            case ReadingStatus.Read:
                if (open is not null) { open.StartedAt ??= now; open.FinishedAt = now; open.UpdatedAt = now; }
                else db.ReadThroughs.Add(new ReadThrough { UserId = row.UserId, WorkId = row.WorkId, StartedAt = now, FinishedAt = now, Format = format, UpdatedAt = now });
                break;
            case ReadingStatus.Abandoned when open is not null:
                open.Abandoned = true;
                open.FinishedAt = now;
                open.UpdatedAt = now;
                break;
            case ReadingStatus.WantToRead when open is not null:
                db.ReadThroughs.Remove(open);
                break;
        }
        row.Status = status;
    }

    /// <summary>Elle girilen okumalardan durumu çıkarır: açık okuma → okuyorum, en son biten → okudum/bıraktım.</summary>
    private async Task SyncFromReadsAsync(UserBook row, CancellationToken ct)
    {
        var reads = await db.ReadThroughs.Where(r => r.UserId == row.UserId && r.WorkId == row.WorkId).ToListAsync(ct);
        if (reads.Any(r => r.IsOpen)) row.Status = ReadingStatus.Reading;
        else if (reads.OrderByDescending(r => r.FinishedAt ?? r.StartedAt).FirstOrDefault() is { } last)
            row.Status = last.Abandoned ? ReadingStatus.Abandoned : ReadingStatus.Read;
        else if (row.Status != ReadingStatus.WantToRead) row.Status = ReadingStatus.WantToRead;
        row.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await SyncDatesAsync(row, ct);
    }

    /// <summary>UserBook'taki tarihleri son okumadan kopyalar (liste ve sıralama için).</summary>
    private async Task SyncDatesAsync(UserBook row, CancellationToken ct)
    {
        var reads = await db.ReadThroughs.AsNoTracking().Where(r => r.UserId == row.UserId && r.WorkId == row.WorkId).ToListAsync(ct);
        var last = reads.Where(r => r.IsOpen).OrderByDescending(r => r.StartedAt).FirstOrDefault()
                   ?? reads.OrderByDescending(r => r.FinishedAt ?? r.StartedAt).FirstOrDefault();
        row.StartedAt = last?.StartedAt;
        row.FinishedAt = last is { Abandoned: false } ? last.FinishedAt : null;
        await db.SaveChangesAsync(ct);
    }

    private async Task RecomputeRatingAsync(int workId, CancellationToken ct)
    {
        var ratings = await db.UserBooks.Where(x => x.WorkId == workId && x.Rating != null).Select(x => x.Rating!.Value).ToListAsync(ct);
        var work = await db.Works.FirstAsync(w => w.Id == workId, ct);
        work.RatingCount = ratings.Count;
        work.RatingAvg = ratings.Count == 0 ? 0 : Math.Round(ratings.Average() / 2.0, 2);
        await db.SaveChangesAsync(ct);
    }
}
