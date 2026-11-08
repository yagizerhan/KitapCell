using KitapCell.Application.Circulation;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

public sealed class HoldAndRenewTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));
    private readonly CirculationService _sut;
    private readonly LoanPolicy _policy = new() { LoanDays = 14, MaxActiveLoans = 3, MaxRenewals = 1, HoldDays = 3 };
    private readonly int _workId;
    private readonly int _ali, _ayse, _can;

    public HoldAndRenewTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        var work = new Work
        {
            Title = "Dune", Category = new Category { Name = "Bilim kurgu" },
            Editions = [new Edition { Copies = [new Copy { Barcode = "KC-1" }] }]
        };
        _db.Works.Add(work);
        var b = new[] { new Borrower { DisplayName = "Ali" }, new Borrower { DisplayName = "Ayşe" }, new Borrower { DisplayName = "Can" } };
        _db.Borrowers.AddRange(b);
        _db.SaveChanges();
        (_workId, _ali, _ayse, _can) = (work.Id, b[0].Id, b[1].Id, b[2].Id);
        _sut = new CirculationService(_db, _clock);
    }

    private Task<CopyStatus> CopyStatusAsync() => _db.Copies.AsNoTracking().Select(c => c.Status).SingleAsync();

    [Fact]
    public async Task Hold_on_available_copy_is_ready_immediately()
    {
        var hold = await _sut.PlaceHoldAsync(_ali, _workId, _policy);

        Assert.NotNull(hold.ReadyAt);
        Assert.Equal(_clock.Now.AddDays(3), hold.ExpiresAt);
        Assert.Equal(CopyStatus.OnHold, await CopyStatusAsync());
    }

    [Fact]
    public async Task Held_copy_can_only_be_lent_to_the_holder()
    {
        await _sut.PlaceHoldAsync(_ali, _workId, _policy);

        var other = await _sut.LendAsync(_ayse, ["KC-1"], _policy);
        Assert.Contains(other.Errors, e => e.Problem == CirculationProblem.HeldForSomeoneElse);

        var mine = await _sut.LendAsync(_ali, ["KC-1"], _policy);
        Assert.True(mine.Succeeded);
        var hold = await _db.Holds.SingleAsync();
        Assert.Equal(mine.Loans[0].Id, hold.FulfilledLoanId);
    }

    [Fact]
    public async Task Returned_copy_goes_to_first_in_queue()
    {
        await _sut.LendAsync(_ali, ["KC-1"], _policy);
        await _sut.PlaceHoldAsync(_ayse, _workId, _policy);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _sut.PlaceHoldAsync(_can, _workId, _policy);

        var result = await _sut.ReturnAsync(["KC-1"], _policy);

        Assert.Equal("Ayşe", Assert.Single(result.Items).HoldFor);
        Assert.Equal(CopyStatus.OnHold, await CopyStatusAsync());
        var ready = await _db.Holds.SingleAsync(h => h.ReadyAt != null);
        Assert.Equal(_ayse, ready.BorrowerId);
    }

    [Fact]
    public async Task Expired_hold_passes_copy_to_next_person()
    {
        await _sut.LendAsync(_ali, ["KC-1"], _policy);
        await _sut.PlaceHoldAsync(_ayse, _workId, _policy);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _sut.PlaceHoldAsync(_can, _workId, _policy);
        await _sut.ReturnAsync(["KC-1"], _policy);

        _clock.Advance(TimeSpan.FromDays(4));
        Assert.Equal(1, await _sut.ExpireHoldsAsync(_policy));

        var ayse = await _db.Holds.SingleAsync(h => h.BorrowerId == _ayse);
        Assert.Equal(HoldCancelReason.Expired, ayse.CancelReason);
        var can = await _db.Holds.SingleAsync(h => h.BorrowerId == _can);
        Assert.NotNull(can.ReadyAt);
        Assert.Equal(CopyStatus.OnHold, await CopyStatusAsync());
    }

    [Fact]
    public async Task Cancelling_last_ready_hold_puts_copy_back_on_shelf()
    {
        var hold = await _sut.PlaceHoldAsync(_ali, _workId, _policy);
        await _sut.CancelHoldAsync(hold.Id, HoldCancelReason.ByBorrower, _policy, borrowerId: _ali);
        Assert.Equal(CopyStatus.Available, await CopyStatusAsync());
    }

    [Fact]
    public async Task Cannot_cancel_someone_elses_hold()
    {
        var hold = await _sut.PlaceHoldAsync(_ali, _workId, _policy);
        var ex = await Assert.ThrowsAsync<CirculationException>(() => _sut.CancelHoldAsync(hold.Id, HoldCancelReason.ByBorrower, _policy, borrowerId: _ayse));
        Assert.Equal(CirculationProblem.HoldNotFound, ex.Error.Problem);
    }

    [Fact]
    public async Task Duplicate_hold_and_hold_on_own_loan_are_rejected()
    {
        await _sut.LendAsync(_ali, ["KC-1"], _policy);
        var own = await Assert.ThrowsAsync<CirculationException>(() => _sut.PlaceHoldAsync(_ali, _workId, _policy));
        Assert.Equal(CirculationProblem.AlreadyBorrowed, own.Error.Problem);

        await _sut.PlaceHoldAsync(_ayse, _workId, _policy);
        var dup = await Assert.ThrowsAsync<CirculationException>(() => _sut.PlaceHoldAsync(_ayse, _workId, _policy));
        Assert.Equal(CirculationProblem.AlreadyHeld, dup.Error.Problem);
    }

    [Fact]
    public async Task Renew_extends_due_date_until_limit()
    {
        var loan = (await _sut.LendAsync(_ali, ["KC-1"], _policy)).Loans[0];
        var due = loan.DueAt;

        var renewed = await _sut.RenewAsync(loan.Id, _policy, borrowerId: _ali);
        Assert.Equal(due.AddDays(14), renewed.DueAt);

        var ex = await Assert.ThrowsAsync<CirculationException>(() => _sut.RenewAsync(loan.Id, _policy));
        Assert.Equal(CirculationProblem.RenewLimitReached, ex.Error.Problem);
    }

    [Fact]
    public async Task Renew_is_blocked_when_someone_is_waiting_or_loan_is_overdue()
    {
        var loan = (await _sut.LendAsync(_ali, ["KC-1"], _policy)).Loans[0];
        await _sut.PlaceHoldAsync(_ayse, _workId, _policy);
        var waiting = await Assert.ThrowsAsync<CirculationException>(() => _sut.RenewAsync(loan.Id, _policy));
        Assert.Equal(CirculationProblem.HasWaitingHolds, waiting.Error.Problem);

        var hold = await _db.Holds.SingleAsync();
        await _sut.CancelHoldAsync(hold.Id, HoldCancelReason.ByStaff, _policy);
        _clock.Advance(TimeSpan.FromDays(20));
        var overdue = await Assert.ThrowsAsync<CirculationException>(() => _sut.RenewAsync(loan.Id, _policy));
        Assert.Equal(CirculationProblem.OverdueCannotRenew, overdue.Error.Problem);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
