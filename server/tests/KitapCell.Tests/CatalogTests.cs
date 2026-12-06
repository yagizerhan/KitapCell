using KitapCell.Application.Catalog;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

public sealed class IsbnTests
{
    [Theory]
    [InlineData("978-0-306-40615-7", "9780306406157")]
    [InlineData("0306406152", "9780306406157")]
    [InlineData("0-8044-2957-X", "9780804429573")]
    [InlineData(" 9780306406157 ", "9780306406157")]
    public void Normalizes_valid_isbns_to_13_digits(string input, string expected) =>
        Assert.Equal(expected, Isbn.Normalize(input));

    [Theory]
    [InlineData("9780306406158")]
    [InlineData("0306406153")]
    [InlineData("12345")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_invalid_isbns(string? input) => Assert.Null(Isbn.Normalize(input));

    [Theory]
    [InlineData("Sabahattin Ali", "Ali, Sabahattin")]
    [InlineData("José Mauro de Vasconcelos", "Vasconcelos, José Mauro de")]
    [InlineData("Platon", "Platon")]
    public void Builds_sort_names(string name, string expected) => Assert.Equal(expected, CatalogService.SortNameOf(name));
}

public sealed class CatalogServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly CatalogService _sut;
    private readonly int _categoryId;

    public CatalogServiceTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        var category = new Category { Name = "Roman" };
        _db.Categories.Add(category);
        _db.SaveChanges();
        _categoryId = category.Id;
        _sut = new CatalogService(_db, TimeProvider.System);
    }

    private NewBook Book(string title, string? isbn, int copies, params string[] authors) =>
        new(title, null, authors, _categoryId, null, "tr", null, isbn, null, 1959, null, copies, "A-07");

    [Fact]
    public async Task Creates_work_edition_and_sequential_barcodes()
    {
        var first = await _sut.CreateAsync(Book("Aylak Adam", "9780306406157", 2, "Yusuf Atılgan"));
        var second = await _sut.CreateAsync(Book("Anayurt Oteli", null, 1, "Yusuf Atılgan"));

        Assert.Equal(["KC-00001", "KC-00002"], first.Barcodes);
        Assert.Equal(["KC-00003"], second.Barcodes);
        Assert.Equal(1, await _db.Authors.CountAsync());
        Assert.Equal("Atılgan, Yusuf", (await _db.Authors.SingleAsync()).SortName);
    }

    [Fact]
    public async Task Same_isbn_adds_copies_to_existing_edition()
    {
        var first = await _sut.CreateAsync(Book("Aylak Adam", "0306406152", 1, "Yusuf Atılgan"));
        var again = await _sut.CreateAsync(Book("Aylak Adam (2. kayıt)", "978-0-306-40615-7", 2, "Yusuf Atılgan"));

        Assert.True(again.AddedToExisting);
        Assert.Equal(first.WorkId, again.WorkId);
        Assert.Equal(1, await _db.Works.CountAsync());
        Assert.Equal(3, await _db.Copies.CountAsync());
    }

    [Fact]
    public async Task Invalid_input_is_rejected_with_field_errors()
    {
        var ex = await Assert.ThrowsAsync<CatalogValidationException>(() =>
            _sut.CreateAsync(Book("", "123", 1) with { CategoryId = 999 }));

        Assert.Contains("title", ex.Errors.Keys);
        Assert.Contains("isbn", ex.Errors.Keys);
        Assert.Contains("categoryId", ex.Errors.Keys);
    }

    [Fact]
    public async Task Updates_work_authors_and_search_text()
    {
        var created = await _sut.CreateAsync(Book("Aylak Adam", "9780306406157", 1, "Yusuf Atılgan"));
        await _sut.UpdateAsync(created.WorkId, new WorkUpdate("Anayurt Oteli", null, ["Yusuf Atılgan", "Başka Yazar"],
            _categoryId, "Açıklama", "tr", 1973, created.EditionId, null, "YKY", 2001, 120));

        var work = await _db.Works.Include(w => w.Authors).Include(w => w.Editions).SingleAsync();
        Assert.Equal("Anayurt Oteli", work.Title);
        Assert.Equal(2, work.Authors.Count);
        Assert.Contains("baska yazar", work.SearchText);
        Assert.Null(work.Editions[0].Isbn13);
        Assert.Equal("YKY", work.Editions[0].Publisher);
    }

    [Fact]
    public async Task Update_rejects_isbn_used_by_another_edition()
    {
        var a = await _sut.CreateAsync(Book("A", "9780306406157", 1, "X"));
        var b = await _sut.CreateAsync(Book("B", null, 1, "X"));
        var ex = await Assert.ThrowsAsync<CatalogValidationException>(() => _sut.UpdateAsync(b.WorkId,
            new WorkUpdate("B", null, ["X"], _categoryId, null, "tr", null, b.EditionId, "9780306406157", null, null, null)));
        Assert.True(ex.Errors.ContainsKey("isbn"));
        Assert.NotEqual(a.WorkId, b.WorkId);
    }

    [Fact]
    public async Task Deletes_work_without_loan_history()
    {
        var created = await _sut.CreateAsync(Book("Silinecek", null, 2, "X"));
        await _sut.DeleteAsync(created.WorkId);
        Assert.False(await _db.Works.AnyAsync());
        Assert.False(await _db.Copies.AnyAsync());
    }

    [Fact]
    public async Task Refuses_to_delete_work_with_loan_history_and_withdraws_copy_instead()
    {
        var created = await _sut.CreateAsync(Book("Geçmişli", null, 1, "X"));
        var copy = await _db.Copies.SingleAsync();
        var borrower = new Borrower { DisplayName = "Ayşe" };
        _db.Borrowers.Add(borrower);
        await _db.SaveChangesAsync();
        _db.Loans.Add(new Loan { CopyId = copy.Id, BorrowerId = borrower.Id, LoanedAt = DateTimeOffset.UtcNow.AddDays(-3),
            DueAt = DateTimeOffset.UtcNow.AddDays(10), ReturnedAt = DateTimeOffset.UtcNow });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<CatalogConflictException>(() => _sut.DeleteAsync(created.WorkId));
        Assert.False(await _sut.DeleteCopyAsync(copy.Id));
        Assert.Equal(CopyStatus.Withdrawn, (await _db.Copies.SingleAsync()).Status);
    }

    [Fact]
    public async Task Copy_on_loan_cannot_change_status()
    {
        await _sut.CreateAsync(Book("Ödünçte", null, 1, "X"));
        var copy = await _db.Copies.SingleAsync();
        copy.Status = CopyStatus.OnLoan;
        var borrower = new Borrower { DisplayName = "Ali" };
        _db.Borrowers.Add(borrower);
        await _db.SaveChangesAsync();
        _db.Loans.Add(new Loan { CopyId = copy.Id, BorrowerId = borrower.Id, LoanedAt = DateTimeOffset.UtcNow, DueAt = DateTimeOffset.UtcNow.AddDays(14) });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<CatalogConflictException>(() => _sut.UpdateCopyAsync(copy.Id, new CopyUpdate("B-1", CopyStatus.Lost, null)));
        await _sut.UpdateCopyAsync(copy.Id, new CopyUpdate("B-1", CopyStatus.OnLoan, "Sırtı yıpranmış"));
        Assert.Equal("B-1", (await _db.Copies.SingleAsync()).Location);
    }

    [Fact]
    public async Task Adds_copies_with_next_barcodes()
    {
        var created = await _sut.CreateAsync(Book("Kopya", null, 1, "X"));
        var codes = await _sut.AddCopiesAsync(created.EditionId, 2, "C-3");
        Assert.Equal(["KC-00002", "KC-00003"], codes);
    }

    [Fact]
    public async Task Bulk_update_assigns_series_and_tags_without_duplicates()
    {
        var a = await _sut.CreateAsync(Book("Kitap 1", null, 1, "X") with { Tags = ["eski", "ortak"] });
        var b = await _sut.CreateAsync(Book("Kitap 2", null, 1, "X") with { Tags = ["ortak"] });
        var c = await _sut.CreateAsync(Book("Kitap 3", null, 1, "X"));

        var updated = await _sut.BulkUpdateAsync(new BulkWorkUpdate(
            [a.WorkId, b.WorkId, c.WorkId],
            AddTags: ["Yeni", "ortak"],
            RemoveTags: ["ESKİ"],
            Series: "Toplu Seri",
            Language: "en"));

        Assert.Equal(3, updated);
        var works = await _db.Works.Include(w => w.Series).Include(w => w.Tags).ThenInclude(t => t.Tag).ToListAsync();
        Assert.All(works, w =>
        {
            Assert.Equal("Toplu Seri", w.Series!.Name);
            Assert.Equal("en", w.Language);
            Assert.Contains(w.Tags, t => t.Tag!.NameKey == "yeni");
            Assert.DoesNotContain(w.Tags, t => t.Tag!.NameKey == "eski");
        });
        Assert.Equal(1, await _db.Series.CountAsync(s => s.Name == "Toplu Seri"));
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
