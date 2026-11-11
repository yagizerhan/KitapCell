using System.IO.Compression;
using System.Text;
using KitapCell.Domain;
using KitapCell.Infrastructure;

namespace KitapCell.Tests;

public sealed class FileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kc-files-" + Guid.NewGuid().ToString("N"));
    private readonly FileStore _sut;

    public FileStoreTests() => _sut = new FileStore(new DataDirectory(_root));

    private static MemoryStream Epub(string mimetype = "application/epub+zip")
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var w = new StreamWriter(zip.CreateEntry("mimetype", CompressionLevel.NoCompression).Open(), Encoding.ASCII))
                w.Write(mimetype);
            using (var w = new StreamWriter(zip.CreateEntry("META-INF/container.xml").Open()))
                w.Write("<container/>");
        }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Detects_pdf_and_stores_by_content_hash()
    {
        var pdf = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\n" + new string('x', 500)));
        var stored = await _sut.SaveAsync(pdf, CancellationToken.None);

        Assert.Equal(FileFormat.Pdf, stored.Format);
        Assert.Matches("^files/[0-9a-f]{2}/[0-9a-f]{64}\\.pdf$", stored.RelativePath);
        Assert.NotNull(_sut.Resolve(stored.RelativePath));
    }

    [Fact]
    public async Task Detects_epub_by_mimetype_entry()
    {
        var stored = await _sut.SaveAsync(Epub(), CancellationToken.None);
        Assert.Equal(FileFormat.Epub, stored.Format);
        Assert.EndsWith(".epub", stored.RelativePath);
    }

    [Fact]
    public async Task Same_content_is_stored_once()
    {
        var a = await _sut.SaveAsync(new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 same")), CancellationToken.None);
        var b = await _sut.SaveAsync(new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 same")), CancellationToken.None);

        Assert.Equal(a.RelativePath, b.RelativePath);
        Assert.Single(Directory.GetFiles(Path.Combine(_root, "files"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Rejects_plain_zip_and_other_files_and_leaves_no_temp_file()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _sut.SaveAsync(Epub("application/zip"), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _sut.SaveAsync(new MemoryStream(Encoding.ASCII.GetBytes("<html>not a book</html>")), CancellationToken.None));

        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "files"), "*", SearchOption.AllDirectories));
    }

    private static MemoryStream Zip(params string[] names)
    {
        var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            foreach (var n in names)
            {
                using var w = new StreamWriter(zip.CreateEntry(n).Open());
                w.Write("x");
            }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Detects_comic_fb2_and_mobi()
    {
        Assert.Equal(FileFormat.Cbz, (await _sut.SaveAsync(Zip("001.jpg", "002.jpg", "ComicInfo.xml"), default)).Format);
        Assert.Equal(FileFormat.Fbz, (await _sut.SaveAsync(Zip("kitap.fb2"), default)).Format);
        var fb2 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><FictionBook xmlns=\"http://www.gribuser.ru/xml/fictionbook/2.0\"></FictionBook>"));
        var stored = await _sut.SaveAsync(fb2, default);
        Assert.Equal(FileFormat.Fb2, stored.Format);
        Assert.EndsWith(".fb2", stored.RelativePath);
        var mobi = new byte[200];
        "BOOKMOBI"u8.CopyTo(mobi.AsSpan(60));
        Assert.Equal(FileFormat.Mobi, (await _sut.SaveAsync(new MemoryStream(mobi), default)).Format);
        Assert.Equal(32, FileStore.PartialMd5(_sut.Resolve(stored.RelativePath)!).Length);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
