using KitapCell.Application.Reading;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

public sealed class ShelfServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));
    private readonly ShelfService _sut;
    private readonly int _work, _u1, _u2;

    public ShelfServiceTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        var work = new Work { Title = "Aylak Adam", Category = new Category { Name = "Roman" } };
        var u1 = new User { DisplayName = "A", Email = "a@x.test", PasswordHash = "-", Role = Roles.Member };
        var u2 = new User { DisplayName = "B", Email = "b@x.test", PasswordHash = "-", Role = Roles.Member };
        _db.AddRange(work, u1, u2);
        _db.SaveChanges();
        (_work, _u1, _u2) = (work.Id, u1.Id, u2.Id);
        _sut = new ShelfService(_db, _clock);
    }

    [Fact]
    public async Task Ratings_update_work_average()
    {
        await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Read, 5, "Çok iyi"));
        await _sut.SetAsync(_u2, _work, new ShelfInput(ReadingStatus.Read, 2, null));
        var w = await _db.Works.AsNoTracking().SingleAsync();
        Assert.Equal(2, w.RatingCount);
        Assert.Equal(3.5, w.RatingAvg);

        await _sut.RemoveAsync(_u1, _work);
        w = await _db.Works.AsNoTracking().SingleAsync();
        Assert.Equal(1, w.RatingCount);
        Assert.Equal(2, w.RatingAvg);
    }

    [Fact]
    public async Task Status_sets_start_and_finish_dates()
    {
        var row = await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Reading, null, null));
        Assert.Equal(_clock.Now, row.StartedAt);
        Assert.Null(row.FinishedAt);

        _clock.Advance(TimeSpan.FromDays(5));
        row = await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Read, null, null));
        Assert.Equal(_clock.Now, row.FinishedAt);
        Assert.Equal(_clock.Now.AddDays(-5), row.StartedAt);
    }

    [Fact]
    public async Task Reading_progress_moves_status_forward_but_not_abandoned()
    {
        await _sut.TouchFromReadingAsync(_u1, _work, finished: false);
        Assert.Equal(ReadingStatus.Reading, (await _db.UserBooks.AsNoTracking().SingleAsync()).Status);
        await _sut.TouchFromReadingAsync(_u1, _work, finished: true);
        Assert.Equal(ReadingStatus.Read, (await _db.UserBooks.AsNoTracking().SingleAsync()).Status);

        await _sut.SetAsync(_u2, _work, new ShelfInput(ReadingStatus.Abandoned, null, null));
        await _sut.TouchFromReadingAsync(_u2, _work, finished: false);
        Assert.Equal(ReadingStatus.Abandoned, (await _db.UserBooks.AsNoTracking().SingleAsync(x => x.UserId == _u2)).Status);
    }

    [Fact]
    public async Task Rejects_invalid_rating()
    {
        await Assert.ThrowsAsync<ShelfException>(() => _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Read, 6, null)));
        await Assert.ThrowsAsync<ShelfException>(() => _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Read, 3.3, null)));
    }

    [Fact]
    public async Task Half_stars_are_stored_and_averaged()
    {
        await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Read, 4.5, null));
        await _sut.SetAsync(_u2, _work, new ShelfInput(ReadingStatus.Read, 3.5, null));
        Assert.Equal(9, (await _db.UserBooks.AsNoTracking().SingleAsync(x => x.UserId == _u1)).Rating);
        Assert.Equal(4.0, (await _db.Works.AsNoTracking().SingleAsync()).RatingAvg);
    }

    [Fact]
    public async Task Reread_keeps_history_and_counts_twice()
    {
        await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Read, null, null));
        _clock.Advance(TimeSpan.FromDays(100));
        await _sut.StartRereadAsync(_u1, _work);
        Assert.Equal(ReadingStatus.Reading, (await _db.UserBooks.AsNoTracking().SingleAsync()).Status);
        _clock.Advance(TimeSpan.FromDays(3));
        var row = await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Read, null, null));

        var reads = await _db.ReadThroughs.AsNoTracking().ToListAsync();
        Assert.Equal(2, reads.Count(r => r.FinishedAt != null));
        Assert.Equal(_clock.Now, row.FinishedAt);
        Assert.Equal(_clock.Now.AddDays(-3), row.StartedAt);
    }

    [Fact]
    public async Task Manual_past_read_sets_status_and_dates()
    {
        var start = new DateTimeOffset(2019, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var end = new DateTimeOffset(2019, 6, 20, 0, 0, 0, TimeSpan.Zero);
        await _sut.AddReadAsync(_u1, _work, new ReadThroughInput(start, end));

        var row = await _db.UserBooks.AsNoTracking().SingleAsync();
        Assert.Equal(ReadingStatus.Read, row.Status);
        Assert.Equal(end, row.FinishedAt);

        var read = await _db.ReadThroughs.SingleAsync();
        await Assert.ThrowsAsync<ShelfException>(() => _sut.UpdateReadAsync(_u1, read.Id, new ReadThroughInput(end, start)));
        await _sut.DeleteReadAsync(_u1, read.Id);
        Assert.Equal(ReadingStatus.WantToRead, (await _db.UserBooks.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Abandoning_closes_the_open_read()
    {
        await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Reading, null, null));
        await _sut.SetAsync(_u1, _work, new ShelfInput(ReadingStatus.Abandoned, null, null));
        var read = await _db.ReadThroughs.AsNoTracking().SingleAsync();
        Assert.True(read.Abandoned);
        Assert.Null((await _db.UserBooks.AsNoTracking().SingleAsync()).FinishedAt);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
