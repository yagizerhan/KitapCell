using KitapCell.Application.Circulation;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan by) => Now += by;
}

public sealed class CirculationServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));
    private readonly CirculationService _sut;
    private readonly LoanPolicy _policy = new() { LoanDays = 14, MaxActiveLoans = 2, FinePerDay = 1m };
    private int _borrowerId;

    public CirculationServiceTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        Seed();
        _sut = new CirculationService(_db, _clock);
    }

    private void Seed()
    {
        var category = new Category { Name = "Roman" };
        var edition = new Edition
        {
            Copies =
            [
                new Copy { Barcode = "KC-1" }, new Copy { Barcode = "KC-2" }, new Copy { Barcode = "KC-3" }
            ]
        };
        _db.Works.Add(new Work { Title = "Aylak Adam", Category = category, Editions = [edition] });
        var borrower = new Borrower { DisplayName = "Mert Kaya" };
        _db.Borrowers.Add(borrower);
        _db.SaveChanges();
        _borrowerId = borrower.Id;
    }

    [Fact]
    public async Task Lend_marks_copy_on_loan_and_sets_due_date()
    {
        var result = await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);

        Assert.True(result.Succeeded);
        var loan = Assert.Single(result.Loans);
        // 9 Kasım 12:00 (İstanbul) + 14 gün → 23 Kasım 23:59:59 İstanbul = 20:59:59 UTC
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 20, 59, 59, TimeSpan.Zero), loan.DueAt);
        Assert.Equal(CopyStatus.OnLoan, (await _db.Copies.SingleAsync(c => c.Barcode == "KC-1")).Status);
    }

    [Fact]
    public async Task Lend_refuses_copy_that_is_already_on_loan()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        var other = new Borrower { DisplayName = "Elif Demir" };
        _db.Borrowers.Add(other);
        await _db.SaveChangesAsync();

        var result = await _sut.LendAsync(other.Id, ["KC-1"], _policy);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Problem == CirculationProblem.CopyNotAvailable);
    }

    [Fact]
    public async Task Lend_respects_the_active_loan_limit()
    {
        var result = await _sut.LendAsync(_borrowerId, ["KC-1", "KC-2", "KC-3"], _policy);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Problem == CirculationProblem.LimitReached);
        Assert.Empty(await _db.Loans.ToListAsync());
    }

    [Fact]
    public async Task Lend_is_blocked_while_borrower_has_an_overdue_book()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        _clock.Advance(TimeSpan.FromDays(20));

        var result = await _sut.LendAsync(_borrowerId, ["KC-2"], _policy);

        Assert.Contains(result.Errors, e => e.Problem == CirculationProblem.BorrowerHasOverdue);
    }

    [Fact]
    public async Task On_time_return_adds_reputation_and_no_fine()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        _clock.Advance(TimeSpan.FromDays(10));

        var result = await _sut.ReturnAsync(["KC-1"], _policy);

        var item = Assert.Single(result.Items);
        Assert.Equal(0, item.DaysLate);
        Assert.Equal(0m, item.Fine);
        Assert.Equal(105, await _sut.GetReputationAsync(_borrowerId, _policy));
        Assert.Empty(await _db.Fines.ToListAsync());
        Assert.Equal(CopyStatus.Available, (await _db.Copies.SingleAsync(c => c.Barcode == "KC-1")).Status);
    }

    [Fact]
    public async Task Late_return_creates_fine_and_lowers_reputation()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        _clock.Advance(TimeSpan.FromDays(14 + 6));

        var result = await _sut.ReturnAsync(["KC-1"], _policy);

        var item = Assert.Single(result.Items);
        Assert.Equal(6, item.DaysLate);
        Assert.Equal(6m, item.Fine);
        Assert.Equal(90, await _sut.GetReputationAsync(_borrowerId, _policy));
        Assert.Equal(6m, (await _db.Fines.SingleAsync()).Amount);
    }

    [Fact]
    public async Task Copy_can_be_lent_again_after_return()
    {
        await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);
        await _sut.ReturnAsync(["KC-1"], _policy);

        var again = await _sut.LendAsync(_borrowerId, ["KC-1"], _policy);

        Assert.True(again.Succeeded);
        Assert.Equal(2, await _db.Loans.CountAsync());
    }

    [Fact]
    public async Task Lend_and_return_accept_case_insensitive_barcodes()
    {
        var lend = await _sut.LendAsync(_borrowerId, [" kc-1 "], _policy);
        Assert.True(lend.Succeeded);

        var ret = await _sut.ReturnAsync(["kc-1"], _policy);
        Assert.Empty(ret.Errors);
        Assert.Single(ret.Items);
        Assert.Equal(CopyStatus.Available, (await _db.Copies.SingleAsync(c => c.Barcode == "KC-1")).Status);
    }

    [Fact]
    public async Task Returning_a_copy_without_open_loan_is_reported()
    {
        var result = await _sut.ReturnAsync(["KC-2"], _policy);

        Assert.Empty(result.Items);
        Assert.Contains(result.Errors, e => e.Problem == CirculationProblem.NoOpenLoan);
    }

    [Theory]
    [InlineData(new int[0], 100)]
    [InlineData(new[] { -10, -10, -10, -10, -10, -10, -10, -10, -10, -10, -10, 5 }, 5)]
    [InlineData(new[] { 500, 500 }, 1000)]
    public void Reputation_is_clamped_at_every_step(int[] deltas, int expected)
    {
        Assert.Equal(expected, CirculationService.ComputeReputation(deltas, new LoanPolicy()));
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
