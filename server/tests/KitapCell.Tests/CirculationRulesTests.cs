using KitapCell.Application.Circulation;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

/// <summary>0.3'te düzeltilen ödünç kuralları: gün sonu, kapalı günler, hesap durumu, ceza eşiği, kayıp…</summary>
public sealed class CirculationRulesTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    // Pazartesi 9 Kasım 2026, 15:00 İstanbul
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero));
    private readonly CirculationService _sut;
    private readonly LoanPolicy _policy = new() { LoanDays = 14, MaxActiveLoans = 3, FinePerDay = 1m, MaxActiveHolds = 1 };
    private readonly int _borrowerId, _userBorrowerId, _workId, _userId;

    public CirculationRulesTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        var category = new Category { Name = "Roman" };
        var work = new Work
        {
            Title = "Aylak Adam", Category = category,
            Editions = [new Edition { Copies = [new Copy { Barcode = "KC-1" }, new Copy { Barcode = "KC-2" }] }]
        };
        var other = new Work
        {
            Title = "Tutunamayanlar", Category = category,
            Editions = [new Edition { Copies = [new Copy { Barcode = "KC-9" }] }]
        };
        _db.Works.AddRange(work, other);
        var user = new User { DisplayName = "Zeynep", PasswordHash = "x", Role = Roles.Member, Status = UserStatus.Active };
        _db.Users.Add(user);
        var plain = new Borrower { DisplayName = "Mert" };
        var member = new Borrower { DisplayName = "Zeynep", User = user };
        _db.Borrowers.AddRange(plain, member);
        _db.SaveChanges();
        (_borrowerId, _userBorrowerId, _workId, _userId) = (plain.Id, member.Id, work.Id, user.Id);
        _sut = new CirculationService(_db, _clock);
    }

    [Fact]
    public async Task Return_later_in_the_day_of_due_date_is_not_late()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        _clock.Advance(TimeSpan.FromDays(14) + TimeSpan.FromHours(5)); // son gün 20:00

        var item = Assert.Single((await _sut.ReturnAsync(["KC-1"], _policy)).Items);

        Assert.Equal(0, item.DaysLate);
        Assert.Equal(0m, item.Fine);
    }

    [Fact]
    public async Task Next_morning_counts_as_one_day_late()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        _clock.Advance(TimeSpan.FromDays(15) - TimeSpan.FromHours(6)); // ertesi gün 09:00

        var item = Assert.Single((await _sut.ReturnAsync(["KC-1"], _policy)).Items);

        Assert.Equal(1, item.DaysLate);
    }

    [Fact]
    public void Due_date_skips_closed_weekdays_and_holidays()
    {
        // 9 Kasım + 12 gün = 21 Kasım cumartesi; hafta sonu kapalı, 23 Kasım tatil → 24 Kasım salı
        var policy = _policy with { ClosedWeekdays = [0, 6], Holidays = ["2026-11-23"] };
        var due = LoanCalendar.DueAt(_clock.Now, 12, policy);
        var local = TimeZoneInfo.ConvertTime(due, LoanCalendar.Zone(policy));
        Assert.Equal(new DateTime(2026, 11, 24, 23, 59, 59), local.DateTime);
    }

    [Fact]
    public async Task Duplicate_barcodes_count_once()
    {
        var result = await _sut.LendAsync(_borrowerId, ["KC-1", "KC-1", " KC-1 ", "KC-2"], _policy with { MaxActiveLoans = 2 });
        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Loans.Count);
    }

    [Fact]
    public async Task Disabled_member_cannot_borrow_or_hold()
    {
        var user = await _db.Users.SingleAsync(u => u.Id == _userId);
        user.Status = UserStatus.Disabled;
        await _db.SaveChangesAsync();

        var result = await _sut.LendAsync(_userBorrowerId, ["KC-1"], _policy);
        Assert.Contains(result.Errors, e => e.Problem == CirculationProblem.BorrowerInactive);
        var ex = await Assert.ThrowsAsync<CirculationException>(() => _sut.PlaceHoldAsync(_userBorrowerId, _workId, _policy));
        Assert.Equal(CirculationProblem.BorrowerInactive, ex.Error.Problem);
    }

    [Fact]
    public async Task Unpaid_fines_over_threshold_block_lending()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        _clock.Advance(TimeSpan.FromDays(20));
        await _sut.ReturnAsync(["KC-1"], _policy); // 6 gün → 6 TL

        var blocked = await _sut.LendAsync(_borrowerId, ["KC-2"], _policy with { FineBlockThreshold = 5m });
        Assert.Contains(blocked.Errors, e => e.Problem == CirculationProblem.BorrowerHasFines);

        var allowed = await _sut.LendAsync(_borrowerId, ["KC-2"], _policy with { FineBlockThreshold = 10m });
        Assert.True(allowed.Succeeded);
    }

    [Fact]
    public async Task Hold_limit_is_separate_from_loan_limit()
    {
        var otherWork = await _db.Works.Where(w => w.Title == "Tutunamayanlar").Select(w => w.Id).SingleAsync();
        await _sut.PlaceHoldAsync(_borrowerId, _workId, _policy);
        var ex = await Assert.ThrowsAsync<CirculationException>(() => _sut.PlaceHoldAsync(_borrowerId, otherWork, _policy));
        Assert.Equal(CirculationProblem.HoldLimitReached, ex.Error.Problem);
    }

    [Fact]
    public async Task Quick_return_gives_no_reputation()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await _sut.ReturnAsync(["KC-1"], _policy);
        Assert.Equal(100, await _sut.GetReputationAsync(_borrowerId, _policy));
    }

    [Fact]
    public async Task Lost_book_closes_loan_and_adds_fee()
    {
        var lent = await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        await _sut.MarkLostAsync(lent.Loans[0].Id, _policy with { LostFee = 75m });

        var loan = await _db.Loans.AsNoTracking().SingleAsync();
        Assert.NotNull(loan.ReturnedAt);
        Assert.Equal(CopyStatus.Lost, (await _db.Copies.AsNoTracking().SingleAsync(c => c.Barcode == "KC-1")).Status);
        Assert.Equal(75m, (await _db.Fines.SingleAsync()).Amount);
        Assert.Empty(await _db.ReputationEvents.ToListAsync());
    }

    [Fact]
    public async Task Copy_back_on_shelf_goes_to_the_waiting_hold()
    {
        // KC-2 hasarlı, KC-1 ödünçte; Zeynep sıraya girer. KC-2 rafa dönünce ona ayrılmalı.
        var c2 = await _db.Copies.SingleAsync(c => c.Barcode == "KC-2");
        c2.Status = CopyStatus.Damaged;
        await _db.SaveChangesAsync();
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        var hold = await _sut.PlaceHoldAsync(_userBorrowerId, _workId, _policy);
        Assert.Null(hold.CopyId);

        c2.Status = CopyStatus.Available;
        await _db.SaveChangesAsync();
        await _sut.SyncCopyAsync(c2.Id, _policy);

        var fresh = await _db.Holds.AsNoTracking().SingleAsync();
        Assert.Equal(c2.Id, fresh.CopyId);
        Assert.Equal(CopyStatus.OnHold, (await _db.Copies.AsNoTracking().SingleAsync(c => c.Id == c2.Id)).Status);
    }

    [Fact]
    public async Task Held_copy_marked_damaged_moves_hold_to_another_copy()
    {
        var hold = await _sut.PlaceHoldAsync(_userBorrowerId, _workId, _policy);
        var held = await _db.Copies.SingleAsync(c => c.Id == hold.CopyId);
        held.Status = CopyStatus.Damaged;
        await _db.SaveChangesAsync();

        await _sut.SyncCopyAsync(held.Id, _policy);

        var fresh = await _db.Holds.AsNoTracking().SingleAsync();
        Assert.NotNull(fresh.CopyId);
        Assert.NotEqual(held.Id, fresh.CopyId);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
