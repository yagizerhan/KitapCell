using System.IO.Compression;
using System.Text;
using KitapCell.Application.Catalog;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using KitapCell.Infrastructure.Ebooks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KitapCell.Tests;

public sealed class EbookImportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kc-ebook-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly EbookImportService _sut;
    private readonly CatalogService _catalog;

    public EbookImportTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        _db.Categories.Add(new Category { Name = "Genel" });
        _db.SaveChanges();
        var dir = new DataDirectory(_root);
        var covers = new CoverStore(dir, new HttpClient(), NullLogger<CoverStore>.Instance);
        _catalog = new CatalogService(_db, TimeProvider.System, covers);
        _sut = new EbookImportService(_db, new FileStore(dir), _catalog, covers, TimeProvider.System, NullLogger<EbookImportService>.Instance);
    }

    private static byte[] Jpeg()
    {
        using var bmp = new SkiaSharp.SKBitmap(300, 450);
        bmp.Erase(SkiaSharp.SKColors.DarkRed);
        using var img = SkiaSharp.SKImage.FromBitmap(bmp);
        return img.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90).ToArray();
    }

    /// <summary>OPF'si Calibre seri bilgisi, ISBN, konu ve EPUB2 kapağı taşıyan küçük bir EPUB.</summary>
    private static MemoryStream Epub(string title, string author, string? isbn = null, string? series = null, string? index = null, bool translator = false)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Text(string name, string body, CompressionLevel level = CompressionLevel.Optimal)
            {
                using var w = new StreamWriter(zip.CreateEntry(name, level).Open(), new UTF8Encoding(false));
                w.Write(body);
            }
            Text("mimetype", "application/epub+zip", CompressionLevel.NoCompression);
            Text("META-INF/container.xml", """<?xml version="1.0"?><container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/></rootfiles></container>""");
            var extra = (isbn is null ? "" : $"<dc:identifier opf:scheme=\"ISBN\">urn:isbn:{isbn}</dc:identifier>")
                        + (series is null ? "" : $"<meta name=\"calibre:series\" content=\"{series}\"/><meta name=\"calibre:series_index\" content=\"{index}\"/>")
                        + (translator ? "<dc:creator opf:role=\"trl\">Çevirmen Kişi</dc:creator>" : "");
            Text("OEBPS/content.opf", $"""
                <?xml version="1.0" encoding="utf-8"?>
                <package xmlns="http://www.idpf.org/2007/opf" xmlns:opf="http://www.idpf.org/2007/opf" version="2.0" unique-identifier="id">
                  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                    <dc:title>{title}</dc:title><dc:creator opf:role="aut">{author}</dc:creator>{extra}
                    <dc:language>tr-TR</dc:language><dc:publisher>Deneme Yayınları</dc:publisher><dc:date>1943-01-01</dc:date>
                    <dc:subject>Roman</dc:subject><dc:description>&lt;p&gt;Bir aşk hikâyesi.&lt;/p&gt;</dc:description>
                    <meta name="cover" content="kapak"/>
                  </metadata>
                  <manifest><item id="kapak" href="images/cover.jpg" media-type="image/jpeg"/><item id="c1" href="c1.xhtml" media-type="application/xhtml+xml"/></manifest>
                  <spine><itemref idref="c1"/></spine>
                </package>
                """);
            Text("OEBPS/c1.xhtml", """<html xmlns="http://www.w3.org/1999/xhtml"><body><p>Merhaba</p></body></html>""");
            using (var s = zip.CreateEntry("OEBPS/images/cover.jpg").Open()) s.Write(Jpeg());
        }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Epub_metadata_creates_book_with_series_cover_and_no_translator_as_author()
    {
        var result = await _sut.ImportAsync(Epub("Kürk Mantolu Madonna", "Sabahattin Ali", "9789753638029", "Ali Külliyatı", "2", translator: true), "x.epub");

        Assert.Equal(EbookImportStatus.Created, result.Status);
        var work = await _db.Works.AsNoTracking().Include(w => w.Series).Include(w => w.Editions).ThenInclude(e => e.Files)
            .Include(w => w.Tags).ThenInclude(t => t.Tag).SingleAsync();
        Assert.Equal("Kürk Mantolu Madonna", work.Title);
        Assert.Equal("Sabahattin Ali", work.AuthorNames);
        Assert.Equal("Ali Külliyatı", work.Series!.Name);
        Assert.Equal(2m, work.SeriesIndex);
        Assert.Equal(1943, work.FirstPublishedYear);
        Assert.Equal("tr", work.Language);
        Assert.Equal("Bir aşk hikâyesi.", work.Description);
        Assert.Contains(work.Tags, t => t.Tag!.Name == "Roman");
        var edition = Assert.Single(work.Editions);
        Assert.Equal("9789753638029", edition.Isbn13);
        Assert.NotNull(edition.CoverPath);
        Assert.Equal(32, Assert.Single(edition.Files).PartialMd5!.Length);
    }

    [Fact]
    public async Task Same_file_is_not_added_twice_and_matching_book_gets_the_file()
    {
        await _catalog.CreateAsync(new NewBook("İnce Memed", null, ["Yaşar Kemal"], (await _db.Categories.FirstAsync()).Id, null, "tr",
            null, null, null, null, null, 1, null));

        var first = await _sut.ImportAsync(Epub("ince memed", "YAŞAR KEMAL"), "a.epub");
        Assert.Equal(EbookImportStatus.Attached, first.Status);
        Assert.Equal(1, await _db.Works.CountAsync());

        var again = await _sut.ImportAsync(Epub("ince memed", "YAŞAR KEMAL"), "a.epub");
        Assert.Equal(EbookImportStatus.Duplicate, again.Status);
        Assert.Equal(1, await _db.DigitalFiles.CountAsync());
    }

    [Fact]
    public async Task Unknown_metadata_falls_back_to_file_name_and_bad_files_fail()
    {
        var pdf = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4\n" + new string('x', 2000)));
        var result = await _sut.ImportAsync(pdf, "Oğuz Atay - Tutunamayanlar.pdf");
        Assert.Equal(EbookImportStatus.Created, result.Status);
        Assert.Equal("Tutunamayanlar", result.Title);
        Assert.Equal("Oğuz Atay", (await _db.Works.SingleAsync()).AuthorNames);

        var bad = await _sut.ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes("<html>değil</html>")), "x.epub");
        Assert.Equal(EbookImportStatus.Failed, bad.Status);
    }

    [Fact]
    public async Task Watched_folder_imports_finished_files_and_quarantines_bad_ones()
    {
        var dir = new DataDirectory(_root);
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped(services, _ => _sut);
        using var provider = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
        var watcher = new EbookFolderWatcher(
            Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(provider),
            dir, NullLogger<EbookFolderWatcher>.Instance);

        var good = Path.Combine(dir.Import, "Sait Faik - Semaver.epub");
        await File.WriteAllBytesAsync(good, Epub("Semaver", "Sait Faik Abasıyanık").ToArray());
        var bad = Path.Combine(dir.Import, "bozuk.epub");
        await File.WriteAllTextAsync(bad, "bu bir e-kitap değil");
        var copying = Path.Combine(dir.Import, "yeni.epub");
        await File.WriteAllBytesAsync(copying, Epub("Yeni", "Biri").ToArray());
        File.SetLastWriteTimeUtc(good, DateTime.UtcNow.AddMinutes(-1));
        File.SetLastWriteTimeUtc(bad, DateTime.UtcNow.AddMinutes(-1));

        Assert.Equal(1, await watcher.ScanAsync(CancellationToken.None));
        Assert.False(File.Exists(good));
        Assert.True(File.Exists(Path.Combine(dir.Import, "hatali", "bozuk.epub")));
        Assert.True(File.Exists(copying)); // hâlâ kopyalanıyor sayılır
        Assert.Equal("Semaver", (await _db.Works.SingleAsync()).Title);
    }

    [Fact]
    public async Task Epub_with_duplicate_refines_does_not_crash()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Text(string name, string body, CompressionLevel level = CompressionLevel.Optimal)
            {
                using var w = new StreamWriter(zip.CreateEntry(name, level).Open(), new UTF8Encoding(false));
                w.Write(body);
            }
            Text("mimetype", "application/epub+zip", CompressionLevel.NoCompression);
            Text("META-INF/container.xml", """<?xml version="1.0"?><container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="content.opf" media-type="application/oebps-package+xml"/></rootfiles></container>""");
            Text("content.opf", """
                <?xml version="1.0" encoding="utf-8"?>
                <package xmlns="http://www.idpf.org/2007/opf" version="3.0">
                  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                    <dc:title>Çift Rol Kitap</dc:title>
                    <dc:creator id="c1">Yazar Bir</dc:creator>
                    <meta refines="#c1" property="role">aut</meta>
                    <meta refines="#c1" property="role">edt</meta>
                  </metadata>
                  <manifest><item id="c" href="c.xhtml" media-type="application/xhtml+xml"/></manifest>
                  <spine><itemref idref="c"/></spine>
                </package>
                """);
        }
        ms.Position = 0;
        var res = await _sut.ImportAsync(ms, "cift.epub");
        Assert.Equal(EbookImportStatus.Created, res.Status);
        Assert.Equal("Çift Rol Kitap", res.Title);
    }

    [Fact]
    public async Task Fb2_parses_decimal_sequence_index_regardless_of_culture()
    {
        var prev = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            var fb2 = """
                <?xml version="1.0" encoding="utf-8"?>
                <FictionBook xmlns="http://www.gribuser.ru/xml/fictionbook/2.0">
                  <description>
                    <title-info>
                      <genre>sf</genre>
                      <author><first-name>Ahmet</first-name><last-name>Ümit</last-name></author>
                      <book-title>Ara Kitap</book-title>
                      <sequence name="Polisiye Seri" number="1.5"/>
                    </title-info>
                  </description>
                  <body><section><p>Metin</p></section></body>
                </FictionBook>
                """;
            var res = await _sut.ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(fb2)), "ara.fb2");
            Assert.Equal(EbookImportStatus.Created, res.Status);
            var work = await _db.Works.SingleAsync(w => w.Id == res.WorkId);
            Assert.Equal(1.5m, work.SeriesIndex);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prev;
        }
    }

    [Fact]
    public async Task Cbz_reads_comic_info_and_first_image_as_cover()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var w = new StreamWriter(zip.CreateEntry("ComicInfo.xml").Open(), new UTF8Encoding(false)))
                w.Write("""
                    <ComicInfo>
                      <Title>Uzay Macerası</Title>
                      <Writer>Ali Yazar</Writer>
                      <Series>Galaksi</Series>
                      <Number>3</Number>
                      <Year>2022</Year>
                      <Genre>Bilim Kurgu, Macera</Genre>
                    </ComicInfo>
                    """);
            using (var s = zip.CreateEntry("001.jpg").Open()) s.Write(Jpeg());
        }
        ms.Position = 0;
        var res = await _sut.ImportAsync(ms, "cizgi.cbz");
        Assert.Equal(EbookImportStatus.Created, res.Status);
        var work = await _db.Works.Include(w => w.Series).Include(w => w.Editions).SingleAsync(w => w.Id == res.WorkId);
        Assert.Equal("Uzay Macerası", work.Title);
        Assert.Equal("Ali Yazar", work.AuthorNames);
        Assert.Equal("Galaksi", work.Series!.Name);
        Assert.Equal(3m, work.SeriesIndex);
        Assert.NotNull(work.Editions[0].CoverPath);
    }

    [Fact]
    public async Task Pdf_reads_metadata_and_embedded_jpeg_cover()
    {
        var jpg = Jpeg();
        var head = Encoding.Latin1.GetBytes(
            "%PDF-1.4\n" +
            "1 0 obj << /Title (PDF Roman) /Author (Deneme Yazar) /CreationDate (D:20210501120000Z) >> endobj\n" +
            $"2 0 obj << /Type /XObject /Subtype /Image /Width 300 /Height 450 /Filter /DCTDecode /Length {jpg.Length} >>\nstream\n");
        var tail = Encoding.Latin1.GetBytes("\nendstream\nendobj\n%%EOF");
        var pdf = new MemoryStream();
        pdf.Write(head);
        pdf.Write(jpg);
        pdf.Write(tail);
        pdf.Position = 0;

        var res = await _sut.ImportAsync(pdf, "ham-dosya.pdf");
        Assert.Equal(EbookImportStatus.Created, res.Status);
        var work = await _db.Works.Include(w => w.Editions).SingleAsync(w => w.Id == res.WorkId);
        Assert.Equal("PDF Roman", work.Title);
        Assert.Equal("Deneme Yazar", work.AuthorNames);
        Assert.Equal(2021, work.FirstPublishedYear);
        Assert.NotNull(work.Editions[0].CoverPath);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }
}
