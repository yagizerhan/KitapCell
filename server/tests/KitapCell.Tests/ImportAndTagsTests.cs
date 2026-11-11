using KitapCell.Application.Catalog;
using KitapCell.Application.Reading;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

public sealed class ImportAndTagsTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));
    private readonly CatalogService _catalog;
    private readonly LibraryImportService _sut;
    private readonly int _user, _category;

    public ImportAndTagsTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        var category = new Category { Name = "Genel" };
        var user = new User { DisplayName = "Ayşe Kaya", Email = "a@x.test", PasswordHash = "-", Role = Roles.Admin };
        _db.AddRange(category, user);
        _db.SaveChanges();
        (_user, _category) = (user.Id, category.Id);
        _catalog = new CatalogService(_db, _clock);
        _sut = new LibraryImportService(_db, _catalog, new ShelfService(_db, _clock), _clock);
    }

    private Task<CreateBookResult> AddAsync(string title, string author, string? isbn = null, string? series = null, params string[] tags) =>
        _catalog.CreateAsync(new NewBook(title, null, [author], _category, null, "tr", null, isbn, null, null, 200, 1, null,
            Series: series, Tags: tags));

    [Fact]
    public async Task Tags_merge_spellings_and_series_is_reused()
    {
        var a = await AddAsync("Yüzüklerin Efendisi 1", "J. R. R. Tolkien", series: "Yüzüklerin Efendisi", tags: ["Fantastik", "fantastik", "#Klasik"]);
        var b = await AddAsync("Yüzüklerin Efendisi 2", "J. R. R. Tolkien", series: "yüzüklerin efendisi", tags: ["FANTASTİK"]);

        Assert.Equal(2, await _db.Tags.CountAsync());
        Assert.Equal(1, await _db.Series.CountAsync());
        var w = await _db.Works.AsNoTracking().SingleAsync(x => x.Id == b.WorkId);
        Assert.Contains("fantastik", w.SearchText);
        Assert.Equal("J. R. R. Tolkien", w.AuthorNames);
        Assert.Equal("Tolkien, J. R. R.", w.AuthorSort);

        var n = await _catalog.BulkUpdateAsync(new BulkWorkUpdate([a.WorkId, b.WorkId], AddTags: ["Okul"], RemoveTags: ["klasik"]));
        Assert.Equal(2, n);
        var names = await _db.WorkTags.Where(t => t.WorkId == a.WorkId).Select(t => t.Tag!.Name).OrderBy(x => x).ToListAsync();
        Assert.Equal(["Fantastik", "Okul"], names);
    }

    [Fact]
    public async Task Import_matches_by_isbn_or_title_and_creates_missing()
    {
        await AddAsync("Kürk Mantolu Madonna", "Sabahattin Ali", isbn: "9789753638029");
        await AddAsync("İnce Memed", "Yaşar Kemal");
        var rows = new List<ImportRow>
        {
            new("Madonna in a Fur Coat", ["Sabahattin Ali"], "9789753638029", ReadingStatus.Read, 4.5, "Harika",
                null, new DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero), ReadCount: 2, Lists: ["favoriler"]),
            new("ince memed", ["Yaşar KEMAL"], null, ReadingStatus.Reading, null, null, null, null),
            new("Bilinmeyen Kitap", ["Biri"], null, ReadingStatus.WantToRead, null, null, null, null, Lists: ["favoriler"]),
        };

        var skipped = await _sut.ImportAsync(_user, rows, createMissing: false);
        Assert.Equal(2, skipped.Matched);
        Assert.Equal(1, skipped.Skipped);

        var created = await _sut.ImportAsync(_user, rows, createMissing: true);
        Assert.Equal(1, created.Created);

        var madonna = await _db.UserBooks.AsNoTracking().SingleAsync(x => x.Work!.Title == "Kürk Mantolu Madonna");
        Assert.Equal(9, madonna.Rating);
        Assert.Equal(ReadingStatus.Read, madonna.Status);
        Assert.Equal(2, await _db.ReadThroughs.CountAsync(r => r.WorkId == madonna.WorkId));
        var list = await _db.BookLists.Include(l => l.Items).SingleAsync();
        Assert.Equal("favoriler", list.Name);
        Assert.Equal(2, list.Items.Count);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
