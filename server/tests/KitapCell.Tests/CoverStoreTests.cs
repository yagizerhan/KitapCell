using KitapCell.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace KitapCell.Tests;

public sealed class CoverStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kc-test-" + Guid.NewGuid().ToString("N"));
    private readonly CoverStore _sut;

    public CoverStoreTests() =>
        _sut = new CoverStore(new DataDirectory(_root), new HttpClient(), NullLogger<CoverStore>.Instance);

    [Theory]
    [InlineData("https://covers.openlibrary.org/b/id/1-L.jpg", true)]
    [InlineData("https://books.google.com/books/content?id=x", true)]
    [InlineData("http://covers.openlibrary.org/b/id/1-L.jpg", false)]
    [InlineData("https://127.0.0.1/admin", false)]
    [InlineData("https://covers.openlibrary.org.evil.test/x.jpg", false)]
    [InlineData("file:///C:/Windows/win.ini", false)]
    public void Only_known_cover_hosts_over_https_are_downloaded(string url, bool allowed) =>
        Assert.Equal(allowed, CoverStore.IsAllowedUrl(url));

    [Fact]
    public async Task Saves_real_png_under_covers_with_relative_path()
    {
        var png = new byte[2048];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);

        var relative = await _sut.SaveAsync(7, new MemoryStream(png), "image/png", CancellationToken.None);

        Assert.Equal("covers/7.png", relative);
        Assert.NotNull(_sut.Resolve(relative));
    }

    [Fact]
    public async Task Rejects_files_that_are_not_images_even_with_image_type()
    {
        var html = System.Text.Encoding.UTF8.GetBytes(new string('<', 2048));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _sut.SaveAsync(1, new MemoryStream(html), "image/jpeg", CancellationToken.None));
    }

    [Fact]
    public async Task Rejects_unsupported_types()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _sut.SaveAsync(1, new MemoryStream(new byte[2048]), "image/svg+xml", CancellationToken.None));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
