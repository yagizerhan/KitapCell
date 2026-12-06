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
    public async Task Thumbnail_is_small_jpeg_and_is_replaced_with_the_cover()
    {
        static MemoryStream Jpeg(SkiaSharp.SKColor color)
        {
            using var bmp = new SkiaSharp.SKBitmap(1200, 1800);
            bmp.Erase(color);
            using var img = SkiaSharp.SKImage.FromBitmap(bmp);
            return new MemoryStream(img.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90).ToArray());
        }
        var rel = await _sut.SaveAsync(9, Jpeg(SkiaSharp.SKColors.Red), "image/jpeg", CancellationToken.None);
        var thumb = await _sut.ThumbnailAsync(9, rel, 300, CancellationToken.None);
        Assert.NotNull(thumb);
        using (var decoded = SkiaSharp.SKBitmap.Decode(thumb))
        {
            Assert.Equal(320, decoded.Width);
            Assert.Equal(480, decoded.Height);
        }
        Assert.Equal(thumb, await _sut.ThumbnailAsync(9, rel, 320, CancellationToken.None));

        await _sut.SaveAsync(9, Jpeg(SkiaSharp.SKColors.Blue), "image/jpeg", CancellationToken.None);
        Assert.False(File.Exists(thumb));
    }

    [Fact]
    public async Task Huge_dimension_image_is_served_as_is_instead_of_decoded()
    {
        // 8000×4000 = 32 MP, sınırın üstünde; tek renk olduğu için PNG dosyası küçük.
        using (var bmp = new SkiaSharp.SKBitmap(8000, 4000))
        {
            bmp.Erase(SkiaSharp.SKColors.White);
            using var img = SkiaSharp.SKImage.FromBitmap(bmp);
            var png = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
            var rel = await _sut.SaveAsync(11, new MemoryStream(png), "image/png", CancellationToken.None);
            Assert.Equal(_sut.Resolve(rel), await _sut.ThumbnailAsync(11, rel, 320, CancellationToken.None));
        }
    }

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

    [Fact]
    public async Task Blocks_redirect_to_disallowed_or_internal_host()
    {
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.Host == "covers.openlibrary.org")
            {
                var res = new HttpResponseMessage(System.Net.HttpStatusCode.Redirect);
                res.Headers.Location = new Uri("https://127.0.0.1/secret.jpg");
                return res;
            }
            throw new InvalidOperationException("Yönlendirilen yasak adrese istek gitmemeliydi!");
        });
        var store = new CoverStore(new DataDirectory(_root), new HttpClient(handler), NullLogger<CoverStore>.Instance);
        Assert.Null(await store.DownloadAsync(50, "https://covers.openlibrary.org/b/id/1-L.jpg", CancellationToken.None));
    }

    [Fact]
    public async Task Allows_redirect_between_allowed_cover_hosts()
    {
        byte[] jpeg;
        using (var bmp = new SkiaSharp.SKBitmap(400, 600))
        {
            using var canvas = new SkiaSharp.SKCanvas(bmp);
            canvas.Clear(SkiaSharp.SKColors.Navy);
            using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Gold };
            for (var i = 0; i < 40; i++) canvas.DrawRect(i * 10, i * 15, 20, 20, paint);
            using var img = SkiaSharp.SKImage.FromBitmap(bmp);
            jpeg = img.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90).ToArray();
        }
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.Host == "covers.openlibrary.org")
            {
                var res = new HttpResponseMessage(System.Net.HttpStatusCode.Found);
                res.Headers.Location = new Uri("https://books.googleusercontent.com/ok.jpg");
                return res;
            }
            var ok = new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(jpeg) };
            ok.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            return ok;
        });
        var store = new CoverStore(new DataDirectory(_root), new HttpClient(handler), NullLogger<CoverStore>.Instance);
        var saved = await store.DownloadAsync(51, "https://covers.openlibrary.org/b/id/1-L.jpg", CancellationToken.None);
        Assert.Equal("covers/51.jpg", saved);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(fn(request));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
