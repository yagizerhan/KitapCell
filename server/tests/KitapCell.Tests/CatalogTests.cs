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

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
