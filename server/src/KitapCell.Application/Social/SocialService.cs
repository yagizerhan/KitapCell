using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application.Social;

public sealed class SocialException(string message) : Exception(message);

/// <summary>Bildirim yazma: susturulan türler atlanır, aynı anahtarlı bildirim ikinci kez yazılmaz.</summary>
public sealed class NotificationService(IAppDbContext db, TimeProvider clock)
{
    public const int MaxPerUser = 500;

    public async Task<bool> NotifyAsync(int userId, NotificationType type, string text, string? link = null,
        int? actorUserId = null, int? workId = null, string? key = null, CancellationToken ct = default)
    {
        var muted = await db.Users.Where(u => u.Id == userId).Select(u => u.MutedNotifications).FirstOrDefaultAsync(ct);
        if (muted is null || IsMuted(muted, type)) return false;
        if (key is not null && await db.Notifications.AnyAsync(n => n.UserId == userId && n.Key == key, ct)) return false;
        db.Notifications.Add(new Notification
        {
            UserId = userId, Type = type, Text = text.Length > 500 ? text[..500] : text, Link = link,
            ActorUserId = actorUserId, WorkId = workId, Key = key, CreatedAt = clock.GetUtcNow()
        });
        await db.SaveChangesAsync(ct);
        return true;
    }

    public static bool IsMuted(string muted, NotificationType type) =>
        muted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(type.ToString(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Ödünç bildirimleri: iadesi 2 gün içinde olan, geciken, hazır ayırtma, yeni ceza.
    /// Arka planda düzenli çalışır; anahtarlar sayesinde her olay kişiye bir kez düşer. Yazılan bildirim sayısını döner.
    /// </summary>
    public async Task<int> ScanCirculationAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var soon = now.AddDays(2);
        var count = 0;
        var dueSoon = await db.Loans.AsNoTracking()
            .Where(l => l.ReturnedAt == null && l.DueAt > now && l.DueAt <= soon && l.Borrower!.UserId != null)
            .Select(l => new { l.Id, l.DueAt, UserId = l.Borrower!.UserId!.Value, l.Copy!.Edition!.WorkId, l.Copy.Edition.Work!.Title })
            .ToListAsync(ct);
        foreach (var l in dueSoon)
            if (await NotifyAsync(l.UserId, NotificationType.DueSoon, $"«{l.Title}» kitabının iade tarihi yaklaştı ({Day(l.DueAt)}).",
                    "/hesabim", workId: l.WorkId, key: $"due:{l.Id}:{l.DueAt.UtcTicks}", ct: ct)) count++;

        var overdue = await db.Loans.AsNoTracking()
            .Where(l => l.ReturnedAt == null && l.DueAt < now && l.Borrower!.UserId != null)
            .Select(l => new { l.Id, l.DueAt, UserId = l.Borrower!.UserId!.Value, l.Copy!.Edition!.WorkId, l.Copy.Edition.Work!.Title })
            .ToListAsync(ct);
        foreach (var l in overdue)
            if (await NotifyAsync(l.UserId, NotificationType.Overdue, $"«{l.Title}» kitabının iade tarihi geçti. Lütfen getir.",
                    "/hesabim", workId: l.WorkId, key: $"overdue:{l.Id}:{l.DueAt.UtcTicks}", ct: ct)) count++;

        var ready = await db.Holds.AsNoTracking()
            .Where(h => h.ReadyAt != null && h.FulfilledLoanId == null && h.CancelledAt == null && h.Borrower!.UserId != null)
            .Select(h => new { h.Id, h.ReadyAt, h.ExpiresAt, UserId = h.Borrower!.UserId!.Value, h.WorkId, h.Work!.Title })
            .ToListAsync(ct);
        foreach (var h in ready)
            if (await NotifyAsync(h.UserId, NotificationType.HoldReady,
                    $"Ayırttığın «{h.Title}» seni bekliyor{(h.ExpiresAt is { } e ? $" ({Day(e)} tarihine kadar)" : "")}.",
                    $"/kitap/{h.WorkId}", workId: h.WorkId, key: $"hold:{h.Id}:{h.ReadyAt!.Value.UtcTicks}", ct: ct)) count++;

        var since = now.AddDays(-30);
        var fines = await db.Fines.AsNoTracking()
            .Where(f => f.PaidAt == null && f.WaivedAt == null && f.CreatedAt > since && f.Loan!.Borrower!.UserId != null)
            .Select(f => new { f.Id, f.Amount, f.Reason, UserId = f.Loan!.Borrower!.UserId!.Value, f.Loan.Copy!.Edition!.Work!.Title })
            .ToListAsync(ct);
        foreach (var f in fines)
            if (await NotifyAsync(f.UserId, NotificationType.FineAdded, $"«{f.Title}» için {f.Amount:0.##} ₺ ceza yazıldı ({f.Reason}).",
                    "/hesabim", key: $"fine:{f.Id}", ct: ct)) count++;
        return count;
    }

    /// <summary>Eski okunmuş bildirimleri temizler; kişi başı en fazla <see cref="MaxPerUser"/> kalır.</summary>
    public async Task PruneAsync(CancellationToken ct = default)
    {
        var cutoff = clock.GetUtcNow().AddDays(-90);
        db.Notifications.RemoveRange(db.Notifications.Where(n => n.ReadAt != null && n.CreatedAt < cutoff));
        await db.SaveChangesAsync(ct);
    }

    private static string Day(DateTimeOffset d) =>
        TimeZoneInfo.ConvertTime(d, TimeZoneInfo.Local).ToString("d MMMM", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
}

/// <summary>
/// Okuma etkinliği ve takip: başladı/bitirdi/puan/yorum akışa yazılır, takipçilere bildirim gider.
/// Etkinliğini paylaşmayan (<see cref="User.ShareActivity"/>) kişiden akışa hiçbir şey düşmez.
/// </summary>
public sealed class ActivityService(IAppDbContext db, NotificationService notes, TimeProvider clock)
{
    public const int MaxCommentLength = 1000;

    public sealed record ShelfSnapshot(ReadingStatus? Status, int? Rating, string? Review, bool IsPrivate);

    /// <summary>Durum/puan/yorum değişikliğinden etkinlik çıkarır. Aynı kitap için 6 saat içindeki aynı tür etkinlik güncellenir.</summary>
    public async Task RecordShelfChangeAsync(int userId, int workId, ShelfSnapshot before, UserBook after, CancellationToken ct = default)
    {
        var kinds = new List<ActivityKind>();
        if (before.Status != after.Status)
            kinds.Add(after.Status switch
            {
                ReadingStatus.Reading => ActivityKind.Started,
                ReadingStatus.Read => ActivityKind.Finished,
                ReadingStatus.Abandoned => ActivityKind.Abandoned,
                _ => ActivityKind.WantToRead
            });
        var reviewShared = after.Review is not null && !after.IsPrivate && !after.HasSpoilers;
        var reviewChanged = after.Review != before.Review || (before.IsPrivate && !after.IsPrivate);
        // Bitirip aynı anda yorum yazınca tek etkinlik: "bitirdi ★4,5 — yorum" (iki bildirim olmasın).
        if (reviewShared && reviewChanged && !kinds.Contains(ActivityKind.Finished)) kinds.Add(ActivityKind.Reviewed);
        else if (after.Rating is not null && after.Rating != before.Rating && !kinds.Contains(ActivityKind.Finished)) kinds.Add(ActivityKind.Rated);
        foreach (var kind in kinds)
            await RecordAsync(userId, kind, workId, rating: after.Rating, excerpt: reviewShared ? after.Review : null, ct: ct);
    }

    public async Task<Activity?> RecordAsync(int userId, ActivityKind kind, int? workId = null, int? listId = null, int? targetUserId = null,
        int? rating = null, string? excerpt = null, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.ShareActivity) return null;
        // Kütüphane sosyal özellikleri kapattıysa akışa yazılmaz.
        if (await db.Settings.AnyAsync(s => s.Key == "social.enabled" && s.ValueJson == "false", ct)) return null;
        var now = clock.GetUtcNow();
        if (excerpt is { Length: > 600 }) excerpt = excerpt[..597] + "…";

        var recent = now.AddHours(-6);
        var existing = await db.Activities.FirstOrDefaultAsync(a => a.UserId == userId && a.Kind == kind && a.WorkId == workId
            && a.BookListId == listId && a.TargetUserId == targetUserId && a.CreatedAt > recent, ct);
        if (existing is not null)
        {
            existing.Rating = rating ?? existing.Rating;
            existing.Excerpt = excerpt ?? existing.Excerpt;
            await db.SaveChangesAsync(ct);
            return existing;
        }
        var activity = new Activity
        {
            UserId = userId, Kind = kind, WorkId = workId, BookListId = listId, TargetUserId = targetUserId,
            Rating = rating, Excerpt = excerpt, CreatedAt = now
        };
        db.Activities.Add(activity);
        await db.SaveChangesAsync(ct);

        // "İstiyorum" ve takip etkinliği takipçilere bildirilmez (gürültü); diğerleri bildirilir.
        var type = kind switch
        {
            ActivityKind.Started => NotificationType.FriendStarted,
            ActivityKind.Finished => NotificationType.FriendFinished,
            ActivityKind.Rated => NotificationType.FriendRated,
            ActivityKind.Reviewed => NotificationType.FriendReviewed,
            ActivityKind.ListShared => NotificationType.FriendList,
            _ => (NotificationType?)null
        };
        if (type is not null)
        {
            var text = await DescribeAsync(activity, user.DisplayName, ct);
            var link = workId is not null ? $"/kitap/{workId}" : listId is not null ? $"/liste/{listId}" : $"/okur/{userId}";
            var followers = await db.Follows.Where(f => f.FolloweeId == userId).Select(f => f.FollowerId).ToListAsync(ct);
            foreach (var f in followers)
                await notes.NotifyAsync(f, type.Value, text, link, userId, workId, $"act:{activity.Id}", ct);
        }
        return activity;
    }

    public async Task<string> DescribeAsync(Activity a, string name, CancellationToken ct = default)
    {
        var title = a.WorkId is null ? null : await db.Works.Where(w => w.Id == a.WorkId).Select(w => w.Title).FirstOrDefaultAsync(ct);
        var stars = a.Rating is { } r ? $" ★{(r / 2.0).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))}" : "";
        return a.Kind switch
        {
            ActivityKind.Started => $"{name} «{title}» okumaya başladı.",
            ActivityKind.Finished => $"{name} «{title}» kitabını bitirdi.{stars}",
            ActivityKind.Rated => $"{name} «{title}» kitabına puan verdi.{stars}",
            ActivityKind.Reviewed => $"{name} «{title}» hakkında yazdı.{stars}",
            ActivityKind.Abandoned => $"{name} «{title}» kitabını yarım bıraktı.",
            ActivityKind.WantToRead => $"{name} «{title}» kitabını okumak istiyor.",
            ActivityKind.ListShared => $"{name} bir liste paylaştı: «{await db.BookLists.Where(l => l.Id == a.BookListId).Select(l => l.Name).FirstOrDefaultAsync(ct)}».",
            ActivityKind.Followed => $"{name} {await db.Users.Where(u => u.Id == a.TargetUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct)} adlı okuru takip etmeye başladı.",
            _ => name
        };
    }

    // ── Takip ────────────────────────────────────────────────────────────────

    public async Task FollowAsync(int followerId, int followeeId, CancellationToken ct = default)
    {
        if (followerId == followeeId) throw new SocialException("Kendini takip edemezsin.");
        var target = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == followeeId && u.Status == UserStatus.Active, ct)
                     ?? throw new KeyNotFoundException();
        if (!target.ShareActivity) throw new SocialException("Bu okur etkinliğini paylaşmıyor.");
        if (await db.Follows.AnyAsync(f => f.FollowerId == followerId && f.FolloweeId == followeeId, ct)) return;
        db.Follows.Add(new Follow { FollowerId = followerId, FolloweeId = followeeId, CreatedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == followerId).Select(u => u.DisplayName).FirstAsync(ct);
        await notes.NotifyAsync(followeeId, NotificationType.NewFollower, $"{name} seni takip etmeye başladı.", $"/okur/{followerId}",
            followerId, key: $"follow:{followerId}", ct: ct);
        await RecordAsync(followerId, ActivityKind.Followed, targetUserId: followeeId, ct: ct);
    }

    public async Task UnfollowAsync(int followerId, int followeeId, CancellationToken ct = default)
    {
        var row = await db.Follows.FirstOrDefaultAsync(f => f.FollowerId == followerId && f.FolloweeId == followeeId, ct);
        if (row is null) return;
        db.Follows.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    // ── Beğeni ve yorum ──────────────────────────────────────────────────────

    /// <summary>Beğeniyi açar/kapatır; yeni beğeni sahibine bildirilir. Son durumu döner.</summary>
    public async Task<bool> ToggleLikeAsync(long activityId, int userId, CancellationToken ct = default)
    {
        var activity = await VisibleAsync(activityId, ct);
        var like = await db.ActivityLikes.FirstOrDefaultAsync(l => l.ActivityId == activityId && l.UserId == userId, ct);
        if (like is not null)
        {
            db.ActivityLikes.Remove(like);
            await db.SaveChangesAsync(ct);
            return false;
        }
        db.ActivityLikes.Add(new ActivityLike { ActivityId = activityId, UserId = userId, CreatedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);
        if (activity.UserId != userId)
        {
            var name = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstAsync(ct);
            await notes.NotifyAsync(activity.UserId, NotificationType.ActivityLiked, $"{name} paylaşımını beğendi.", "/akis",
                userId, activity.WorkId, $"like:{activityId}:{userId}", ct);
        }
        return true;
    }

    public async Task<ActivityComment> CommentAsync(long activityId, int userId, string text, CancellationToken ct = default)
    {
        text = text.Trim();
        if (text.Length is 0 or > MaxCommentLength) throw new SocialException($"Yorum 1–{MaxCommentLength} karakter olmalı.");
        var activity = await VisibleAsync(activityId, ct);
        var comment = new ActivityComment { ActivityId = activityId, UserId = userId, Text = text, CreatedAt = clock.GetUtcNow() };
        db.ActivityComments.Add(comment);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstAsync(ct);
        // Paylaşımın sahibine ve daha önce yorum yazanlara.
        var others = await db.ActivityComments.Where(c => c.ActivityId == activityId).Select(c => c.UserId).Distinct().ToListAsync(ct);
        foreach (var to in others.Append(activity.UserId).Distinct().Where(u => u != userId))
            await notes.NotifyAsync(to, NotificationType.ActivityComment,
                $"{name} {(to == activity.UserId ? "paylaşımına" : "yorum yaptığın paylaşıma")} yazdı: “{(text.Length > 80 ? text[..80] + "…" : text)}”",
                "/akis", userId, activity.WorkId, $"comment:{comment.Id}:{to}", ct);
        return comment;
    }

    public async Task DeleteCommentAsync(long commentId, int userId, bool moderator, CancellationToken ct = default)
    {
        var c = await db.ActivityComments.Include(x => x.Activity).FirstOrDefaultAsync(x => x.Id == commentId, ct) ?? throw new KeyNotFoundException();
        if (c.UserId != userId && c.Activity!.UserId != userId && !moderator) throw new KeyNotFoundException();
        db.ActivityComments.Remove(c);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Activity> VisibleAsync(long activityId, CancellationToken ct) =>
        await db.Activities.AsNoTracking().FirstOrDefaultAsync(a => a.Id == activityId && a.User!.ShareActivity, ct)
        ?? throw new KeyNotFoundException();

    // ── Katalog ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Yeni eklenen kitap: aynı seriden ya da aynı yazardan kitap okumuş/okumak isteyenlere haber verilir.
    /// </summary>
    public async Task NewWorkAsync(int workId, CancellationToken ct = default)
    {
        var work = await db.Works.AsNoTracking().Where(w => w.Id == workId)
            .Select(w => new { w.Title, w.SeriesId, Series = w.Series != null ? w.Series.Name : null, Authors = w.Authors.Select(a => a.AuthorId).ToList(), AuthorName = w.Authors.Select(a => a.Author!.Name).FirstOrDefault() })
            .FirstOrDefaultAsync(ct);
        if (work is null) return;
        var notified = new HashSet<int>();
        if (work.SeriesId is not null)
        {
            var readers = await db.UserBooks.Where(x => x.WorkId != workId && x.Work!.SeriesId == work.SeriesId).Select(x => x.UserId).Distinct().ToListAsync(ct);
            foreach (var u in readers)
                if (notified.Add(u))
                    await notes.NotifyAsync(u, NotificationType.NewInSeries, $"«{work.Series}» serisinden yeni kitap kütüphanede: «{work.Title}».",
                        $"/kitap/{workId}", workId: workId, key: $"new:{workId}", ct: ct);
        }
        if (work.Authors.Count > 0)
        {
            var fans = await db.UserBooks
                .Where(x => x.WorkId != workId && x.Work!.Authors.Any(a => work.Authors.Contains(a.AuthorId))
                            && (x.Rating >= 8 || x.Status == ReadingStatus.WantToRead))
                .Select(x => x.UserId).Distinct().ToListAsync(ct);
            foreach (var u in fans)
                if (notified.Add(u))
                    await notes.NotifyAsync(u, NotificationType.NewByAuthor, $"{work.AuthorName} kitabı kütüphanede: «{work.Title}».",
                        $"/kitap/{workId}", workId: workId, key: $"new:{workId}", ct: ct);
        }
    }

    /// <summary>"Okuyacağım" rafındaki kitabın kopyası rafa döndü (sadece rafta kopyası yokken listeye eklenenler).</summary>
    public async Task WantedAvailableAsync(int workId, CancellationToken ct = default)
    {
        var title = await db.Works.Where(w => w.Id == workId).Select(w => w.Title).FirstOrDefaultAsync(ct);
        if (title is null) return;
        var wanting = await db.UserBooks.Where(x => x.WorkId == workId && x.Status == ReadingStatus.WantToRead).Select(x => x.UserId).ToListAsync(ct);
        var day = clock.GetUtcNow().ToString("yyyyMMdd");
        foreach (var u in wanting)
            await notes.NotifyAsync(u, NotificationType.WantedAvailable, $"Okumak istediğin «{title}» şu an rafta.", $"/kitap/{workId}",
                workId: workId, key: $"avail:{workId}:{day}", ct: ct);
    }
}
