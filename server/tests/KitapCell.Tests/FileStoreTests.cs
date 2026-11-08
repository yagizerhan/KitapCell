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

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
