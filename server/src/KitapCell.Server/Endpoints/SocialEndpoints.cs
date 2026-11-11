using System.Security.Claims;
using KitapCell.Application.Social;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record NotificationDto(long Id, NotificationType Type, string Text, string? Link, int? ActorUserId, int? WorkId,
    int? CoverEditionId, DateTimeOffset CreatedAt, bool Read);

public sealed record NotificationPage(IReadOnlyList<NotificationDto> Items, int Unread);

public sealed record MarkRead(IReadOnlyList<long>? Ids);

public sealed record SocialSettings(bool ShareActivity, IReadOnlyList<NotificationType> Muted);

public sealed record CommentDto(long Id, int UserId, string UserName, string Text, DateTimeOffset CreatedAt, bool CanDelete);

public sealed record ActivityDto(long Id, int UserId, string UserName, ActivityKind Kind, int? WorkId, string? Title,
    IReadOnlyList<string> Authors, int? CoverEditionId, int? ListId, string? ListName, int? TargetUserId, string? TargetName,
    double? Rating, string? Excerpt, DateTimeOffset CreatedAt, int Likes, bool LikedByMe, IReadOnlyList<CommentDto> Comments);

public sealed record NewComment(string Text);

public sealed record PersonRow(int Id, string Name, int Read, int Followers, bool Following, bool IsMe);

public sealed record Profile(int Id, string Name, bool IsMe, bool Following, bool FollowsYou, int Followers, int FollowingCount,
    int ReadTotal, int ReadThisYear, IReadOnlyList<WorkListItem> Reading, IReadOnlyList<BookListDto> Lists, IReadOnlyList<ActivityDto> Activity);

/// <summary>Bildirim zili, okuma akışı, beğeni/yorum, okur profilleri ve takip.</summary>
public static class SocialEndpoints
{
    public const string SocialEnabledKey = "social.enabled";

    public static void MapSocialEndpoints(this RouteGroupBuilder api)
    {
        var me = api.MapGroup("/me").WithTags("Bildirim").RequireAuthorization();

        me.MapGet("/notifications", async (long? before, int? take, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var uid = user.UserId()!.Value;
            var size = Math.Clamp(take ?? 30, 1, 100);
            var q = db.Notifications.AsNoTracking().Where(n => n.UserId == uid);
            if (before is not null) q = q.Where(n => n.Id < before);
            var rows = await q.OrderByDescending(n => n.Id).Take(size)
                .Select(n => new NotificationDto(n.Id, n.Type, n.Text, n.Link, n.ActorUserId, n.WorkId,
                    n.WorkId == null ? null : db.Editions.Where(e => e.WorkId == n.WorkId && e.CoverPath != null).Select(e => (int?)e.Id).FirstOrDefault(),
                    n.CreatedAt, n.ReadAt != null))
                .ToListAsync();
            var unread = await db.Notifications.CountAsync(n => n.UserId == uid && n.ReadAt == null);
            return Results.Ok(new NotificationPage(rows, unread));
        });

        me.MapGet("/notifications/unread", async (ClaimsPrincipal user, KitapCellDbContext db) =>
            Results.Ok(new { count = await db.Notifications.CountAsync(n => n.UserId == user.UserId() && n.ReadAt == null) }));

        me.MapPost("/notifications/read", async (MarkRead body, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            var uid = user.UserId()!.Value;
            var q = db.Notifications.Where(n => n.UserId == uid && n.ReadAt == null);
            if (body.Ids is { Count: > 0 } ids) q = q.Where(n => ids.Contains(n.Id));
            var now = clock.GetUtcNow();
            foreach (var n in await q.ToListAsync()) n.ReadAt = now;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        me.MapDelete("/notifications/{id:long}", async (long id, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == user.UserId());
            if (n is null) return Results.NotFound();
            db.Notifications.Remove(n);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        me.MapGet("/social", async (ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == user.UserId());
            return Results.Ok(new SocialSettings(u.ShareActivity, ParseMuted(u.MutedNotifications)));
        });

        me.MapPut("/social", async (SocialSettings body, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var u = await db.Users.FirstAsync(x => x.Id == user.UserId());
            u.ShareActivity = body.ShareActivity;
            u.MutedNotifications = string.Join(',', body.Muted.Where(Enum.IsDefined).Distinct());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ── Akış ─────────────────────────────────────────────────────────────
        var social = api.MapGroup("").WithTags("Sosyal").RequireAuthorization()
            .AddEndpointFilter(async (ctx, next) =>
            {
                var settings = ctx.HttpContext.RequestServices.GetRequiredService<SettingsStore>();
                return await settings.GetAsync(SocialEnabledKey, true) ? await next(ctx) : Results.NotFound();
            });

        social.MapGet("/feed", async (string? scope, long? before, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var uid = user.UserId()!.Value;
            var q = db.Activities.AsNoTracking().Where(a => a.User!.ShareActivity && a.User.Status == UserStatus.Active);
            if (scope != "all")
            {
                var following = db.Follows.Where(f => f.FollowerId == uid).Select(f => f.FolloweeId);
                q = q.Where(a => following.Contains(a.UserId) || a.UserId == uid);
            }
            if (before is not null) q = q.Where(a => a.Id < before);
            return Results.Ok(await ActivitiesAsync(db, q.OrderByDescending(a => a.Id).Take(30), uid, user));
        });

        social.MapPost("/activities/{id:long}/like", async (long id, ClaimsPrincipal user, ActivityService activity) =>
        {
            try { return Results.Ok(new { liked = await activity.ToggleLikeAsync(id, user.UserId()!.Value) }); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        social.MapPost("/activities/{id:long}/comments", async (long id, NewComment body, ClaimsPrincipal user, ActivityService activity) =>
        {
            try
            {
                var c = await activity.CommentAsync(id, user.UserId()!.Value, body.Text ?? "");
                return Results.Ok(new { c.Id });
            }
            catch (SocialException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        social.MapDelete("/comments/{id:long}", async (long id, ClaimsPrincipal user, ActivityService activity) =>
        {
            try
            {
                await activity.DeleteCommentAsync(id, user.UserId()!.Value, user.HasClaim(AuthClaims.Permission, Permissions.MembersWrite));
                return Results.NoContent();
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        // ── Okurlar ──────────────────────────────────────────────────────────
        social.MapGet("/people", async (string? q, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var uid = user.UserId()!.Value;
            var query = db.Users.AsNoTracking().Where(u => u.Status == UserStatus.Active && (u.ShareActivity || u.Id == uid));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = $"%{q.Trim()}%";
                query = query.Where(u => EF.Functions.Like(u.DisplayName, term));
            }
            // EF kayıt (record) üzerinden sıralayamıyor; önce anonim tip, sonra DTO.
            var rows = await query
                .Select(u => new
                {
                    u.Id, u.DisplayName,
                    Read = db.ReadThroughs.Count(r => r.UserId == u.Id && r.FinishedAt != null && !r.Abandoned),
                    Followers = db.Follows.Count(f => f.FolloweeId == u.Id),
                    Following = db.Follows.Any(f => f.FollowerId == uid && f.FolloweeId == u.Id)
                })
                .OrderByDescending(p => p.Following).ThenByDescending(p => p.Read).ThenBy(p => p.DisplayName)
                .Take(60).ToListAsync();
            return Results.Ok(rows.Select(p => new PersonRow(p.Id, p.DisplayName, p.Read, p.Followers, p.Following, p.Id == uid)));
        });

        social.MapGet("/people/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            var uid = user.UserId()!.Value;
            var p = await db.Users.AsNoTracking().Where(u => u.Id == id && u.Status == UserStatus.Active && (u.ShareActivity || u.Id == uid))
                .Select(u => new { u.Id, u.DisplayName }).FirstOrDefaultAsync();
            if (p is null) return Results.NotFound();
            var year = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), clock.LocalTimeZone).Year;
            var yearStart = new DateTimeOffset(year, 1, 1, 0, 0, 0, clock.LocalTimeZone.GetUtcOffset(new DateTime(year, 1, 1)));
            var finished = db.ReadThroughs.Where(r => r.UserId == id && r.FinishedAt != null && !r.Abandoned);
            var readingIds = await db.UserBooks.Where(x => x.UserId == id && x.Status == ReadingStatus.Reading)
                .OrderByDescending(x => x.UpdatedAt).Select(x => x.WorkId).Take(12).ToListAsync();
            var reading = await db.Works.AsNoTracking().Where(w => readingIds.Contains(w.Id)).Select(CatalogEndpoints.ListItem).ToListAsync();
            var lists = (await PersonalEndpoints.ListsForAsync(db, uid, id)).ToList();
            var activity = await ActivitiesAsync(db, db.Activities.AsNoTracking().Where(a => a.UserId == id).OrderByDescending(a => a.Id).Take(20), uid, user);
            return Results.Ok(new Profile(p.Id, p.DisplayName, id == uid,
                await db.Follows.AnyAsync(f => f.FollowerId == uid && f.FolloweeId == id),
                await db.Follows.AnyAsync(f => f.FollowerId == id && f.FolloweeId == uid),
                await db.Follows.CountAsync(f => f.FolloweeId == id),
                await db.Follows.CountAsync(f => f.FollowerId == id),
                await finished.CountAsync(), await finished.CountAsync(r => r.FinishedAt >= yearStart),
                reading, lists, activity));
        });

        social.MapPost("/people/{id:int}/follow", async (int id, ClaimsPrincipal user, ActivityService activity) =>
        {
            try { await activity.FollowAsync(user.UserId()!.Value, id); return Results.NoContent(); }
            catch (SocialException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        social.MapDelete("/people/{id:int}/follow", async (int id, ClaimsPrincipal user, ActivityService activity) =>
        {
            await activity.UnfollowAsync(user.UserId()!.Value, id);
            return Results.NoContent();
        });
    }

    internal static IReadOnlyList<NotificationType> ParseMuted(string muted) =>
        muted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Enum.TryParse<NotificationType>(s, out var t) ? t : (NotificationType?)null)
            .Where(t => t is not null).Select(t => t!.Value).ToList();

    private static async Task<List<ActivityDto>> ActivitiesAsync(KitapCellDbContext db, IQueryable<Activity> query, int me, ClaimsPrincipal user)
    {
        var moderator = user.HasClaim(AuthClaims.Permission, Permissions.MembersWrite);
        var rows = await query.Select(a => new
        {
            a.Id, a.UserId, UserName = a.User!.DisplayName, a.Kind, a.WorkId, Title = a.Work != null ? a.Work.Title : null,
            Authors = Work.SplitAuthors(a.Work != null ? a.Work.AuthorNames : null),
            Cover = a.Work != null ? a.Work.Editions.Where(e => e.CoverPath != null).Select(e => (int?)e.Id).FirstOrDefault() : null,
            a.BookListId, ListName = db.BookLists.Where(l => l.Id == a.BookListId).Select(l => l.Name).FirstOrDefault(),
            a.TargetUserId, TargetName = db.Users.Where(u => u.Id == a.TargetUserId).Select(u => u.DisplayName).FirstOrDefault(),
            a.Rating, a.Excerpt, a.CreatedAt,
            Likes = a.Likes.Count, Liked = a.Likes.Any(l => l.UserId == me),
            Comments = a.Comments.OrderBy(c => c.Id).Select(c => new { c.Id, c.UserId, Name = c.User!.DisplayName, c.Text, c.CreatedAt }).ToList()
        }).ToListAsync();
        return rows.Select(a => new ActivityDto(a.Id, a.UserId, a.UserName, a.Kind, a.WorkId, a.Title, a.Authors, a.Cover,
            a.BookListId, a.ListName, a.TargetUserId, a.TargetName, a.Rating / 2.0, a.Excerpt, a.CreatedAt, a.Likes, a.Liked,
            a.Comments.Select(c => new CommentDto(c.Id, c.UserId, c.Name, c.Text, c.CreatedAt, c.UserId == me || a.UserId == me || moderator)).ToList())).ToList();
    }
}

/// <summary>Ödünç bildirimlerini 15 dakikada bir tarar; günde bir eski bildirimleri temizler.</summary>
public sealed class NotificationScanService(IServiceScopeFactory scopes, ILogger<NotificationScanService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        var lastPrune = DateTime.MinValue;
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var notes = scope.ServiceProvider.GetRequiredService<NotificationService>();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var n = await notes.ScanCirculationAsync(stoppingToken);
                if (n > 0 || sw.ElapsedMilliseconds > 500)
                    log.LogInformation("Ödünç bildirimi taraması: {Count} yeni, {Ms} ms", n, sw.ElapsedMilliseconds);
                if (DateTime.UtcNow - lastPrune > TimeSpan.FromDays(1))
                {
                    await notes.PruneAsync(stoppingToken);
                    // Sorgu planlayıcısının istatistiklerini günde bir tazele (SQLite önerisi; ucuz).
                    var db = scope.ServiceProvider.GetRequiredService<KitapCellDbContext>();
                    await db.Database.ExecuteSqlRawAsync("PRAGMA optimize;", stoppingToken);
                    lastPrune = DateTime.UtcNow;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Bildirim taraması başarısız");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
