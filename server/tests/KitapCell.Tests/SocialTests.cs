using KitapCell.Application.Circulation;
using KitapCell.Application.Reading;
using KitapCell.Application.Social;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

public sealed class SocialTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));
    private readonly NotificationService _notes;
    private readonly ActivityService _activity;
    private readonly ShelfService _shelf;
    private readonly int _ayse, _mert, _work;

    public SocialTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        var work = new Work
        {
            Title = "Aylak Adam", Category = new Category { Name = "Roman" },
            Editions = [new Edition { Copies = [new Copy { Barcode = "KC-1" }] }]
        };
        var ayse = new User { DisplayName = "Ayşe", Email = "a@x.test", PasswordHash = "-", Role = Roles.Member };
        var mert = new User { DisplayName = "Mert", Email = "m@x.test", PasswordHash = "-", Role = Roles.Member };
        _db.AddRange(work, ayse, mert);
        _db.SaveChanges();
        (_ayse, _mert, _work) = (ayse.Id, mert.Id, work.Id);
        _notes = new NotificationService(_db, _clock);
        _activity = new ActivityService(_db, _notes, _clock);
        _shelf = new ShelfService(_db, _clock, _activity);
    }

    private Task<List<Notification>> NotesOf(int user) => _db.Notifications.AsNoTracking().Where(n => n.UserId == user).ToListAsync();

    [Fact]
    public async Task Followers_get_notified_when_a_friend_finishes_a_book()
    {
        await _activity.FollowAsync(_mert, _ayse);
        Assert.Contains(await NotesOf(_ayse), n => n.Type == NotificationType.NewFollower);

        await _shelf.SetAsync(_ayse, _work, new ShelfInput(ReadingStatus.Read, 4.5, "Çok güzel"));

        var mine = await NotesOf(_mert);
        var n = Assert.Single(mine, x => x.Type == NotificationType.FriendFinished);
        Assert.Contains("Aylak Adam", n.Text);
        Assert.DoesNotContain(mine, x => x.Type == NotificationType.FriendReviewed);
        var act = await _db.Activities.SingleAsync(a => a.UserId == _ayse && a.WorkId == _work);
        Assert.Equal("Çok güzel", act.Excerpt);

        await _shelf.SetAsync(_ayse, _work, new ShelfInput(ReadingStatus.Read, 4.5, "Çok güzel, tekrar okurum"));
        Assert.Contains(await NotesOf(_mert), x => x.Type == NotificationType.FriendReviewed);
    }

    [Fact]
    public async Task Private_users_and_import_leave_no_activity()
    {
        var ayse = await _db.Users.SingleAsync(u => u.Id == _ayse);
        ayse.ShareActivity = false;
        await _db.SaveChangesAsync();
        await _shelf.SetAsync(_ayse, _work, new ShelfInput(ReadingStatus.Read, 5, null));
        Assert.Empty(await _db.Activities.ToListAsync());

        _shelf.SuppressActivity = true;
        await _shelf.SetAsync(_mert, _work, new ShelfInput(ReadingStatus.Read, 5, null));
        Assert.Empty(await _db.Activities.ToListAsync());
    }

    [Fact]
    public async Task Spoiler_or_private_review_is_not_shared()
    {
        await _shelf.SetAsync(_ayse, _work, new ShelfInput(ReadingStatus.Reading, null, "Katil uşak", HasSpoilers: true));
        Assert.DoesNotContain(await _db.Activities.ToListAsync(), a => a.Kind == ActivityKind.Reviewed);
    }

    [Fact]
    public async Task Likes_and_comments_notify_owner_once_and_muted_types_are_skipped()
    {
        await _shelf.SetAsync(_ayse, _work, new ShelfInput(ReadingStatus.Read, null, null));
        var act = await _db.Activities.SingleAsync();
        Assert.True(await _activity.ToggleLikeAsync(act.Id, _mert));
        Assert.False(await _activity.ToggleLikeAsync(act.Id, _mert));
        Assert.True(await _activity.ToggleLikeAsync(act.Id, _mert));
        Assert.Single(await NotesOf(_ayse), n => n.Type == NotificationType.ActivityLiked);

        var ayse = await _db.Users.SingleAsync(u => u.Id == _ayse);
        ayse.MutedNotifications = nameof(NotificationType.ActivityComment);
        await _db.SaveChangesAsync();
        await _activity.CommentAsync(act.Id, _mert, "Ben de okudum!");
        Assert.DoesNotContain(await NotesOf(_ayse), n => n.Type == NotificationType.ActivityComment);
        await Assert.ThrowsAsync<SocialException>(() => _activity.CommentAsync(act.Id, _mert, "   "));
    }

    [Fact]
    public async Task Circulation_scan_notifies_due_soon_and_overdue_once()
    {
        var borrower = new Borrower { DisplayName = "Ayşe", UserId = _ayse };
        _db.Borrowers.Add(borrower);
        await _db.SaveChangesAsync();
        var circulation = new CirculationService(_db, _clock);
        await circulation.LendAsync(borrower.Id, ["KC-1"], new LoanPolicy { LoanDays = 1 });

        Assert.Equal(1, await _notes.ScanCirculationAsync());
        Assert.Equal(0, await _notes.ScanCirculationAsync());
        _clock.Advance(TimeSpan.FromDays(3));
        Assert.Equal(1, await _notes.ScanCirculationAsync());
        var types = (await NotesOf(_ayse)).Select(n => n.Type).ToList();
        Assert.Equal([NotificationType.DueSoon, NotificationType.Overdue], types);
    }

    [Fact]
    public async Task New_book_in_series_notifies_readers()
    {
        var series = new Series { Name = "Seri", NameKey = "seri" };
        var w1 = await _db.Works.SingleAsync();
        w1.Series = series;
        await _db.SaveChangesAsync();
        await _shelf.SetAsync(_mert, w1.Id, new ShelfInput(ReadingStatus.Read, null, null));
        var w2 = new Work { Title = "İkinci", CategoryId = w1.CategoryId, Series = series };
        _db.Works.Add(w2);
        await _db.SaveChangesAsync();

        await _activity.NewWorkAsync(w2.Id);
        await _activity.NewWorkAsync(w2.Id);

        Assert.Single(await NotesOf(_mert), n => n.Type == NotificationType.NewInSeries);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
