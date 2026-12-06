using KitapCell.Application.Catalog;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace KitapCell.Infrastructure;

public sealed class CoverStore(DataDirectory dir, HttpClient http, ILogger<CoverStore> log) : ICoverStore
{
    public const long MaxBytes = 5 * 1024 * 1024;

    // İstemci kapak adresini kendisi gönderebildiği için sunucunun rastgele adreslere istek
    // atmasını (SSRF) engelliyoruz: sadece meta veri sağlayıcılarının kapak sunucuları.
    private static readonly string[] AllowedHosts =
        ["covers.openlibrary.org", "books.google.com", "books.googleusercontent.com"];

    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp"
    };

    public static bool IsAllowedUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u)
        && u.Scheme == Uri.UriSchemeHttps
        && AllowedHosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase)
                                 || u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    private const int MaxRedirects = 3;

    public async Task<string?> DownloadAsync(int editionId, string url, CancellationToken ct)
    {
        if (!IsAllowedUrl(url)) return null;
        try
        {
            var current = new Uri(url, UriKind.Absolute);
            for (var hop = 0; hop <= MaxRedirects; hop++)
            {
                using var res = await http.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, ct);
                var code = (int)res.StatusCode;
                if (code is 301 or 302 or 303 or 307 or 308 && res.Headers.Location is { } location)
                {
                    var next = new Uri(current, location);
                    if (!IsAllowedUrl(next.ToString()))
                    {
                        log.LogWarning("Kapak indirme yönlendirmesi engellendi: {From} -> {To}", current, next);
                        return null;
                    }
                    current = next;
                    continue;
                }
                if (!res.IsSuccessStatusCode) return null;
                var type = res.Content.Headers.ContentType?.MediaType ?? "";
                if (res.Content.Headers.ContentLength is > MaxBytes) return null;
                await using var stream = await res.Content.ReadAsStreamAsync(ct);
                return await SaveAsync(editionId, stream, type, ct);
            }
            log.LogWarning("Kapak indirmede çok fazla yönlendirme: {Url}", url);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or UriFormatException)
        {
            log.LogWarning(ex, "Kapak indirilemedi: {Url}", url);
            return null;
        }
    }

    public async Task<string> SaveAsync(int editionId, Stream content, string contentType, CancellationToken ct)
    {
        if (!Extensions.TryGetValue(contentType, out var ext))
            throw new InvalidDataException("Kapak JPEG, PNG veya WebP olmalı.");

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw new InvalidDataException("Kapak en fazla 5 MB olabilir.");
            buffer.Write(chunk, 0, read);
        }
        // Open Library kapak yoksa 1x1 piksellik boş görsel döndürür; çok küçük dosyaları kapak saymayalım.
        if (buffer.Length < 1024) throw new InvalidDataException("Kapak görseli boş.");
        if (!LooksLikeImage(buffer.GetBuffer(), ext)) throw new InvalidDataException("Dosya bir görsel değil.");

        foreach (var old in Directory.EnumerateFiles(dir.Covers, $"{editionId}.*")) File.Delete(old);
        DeleteThumbnails(editionId);
        var relative = Path.Combine("covers", $"{editionId}{ext}");
        await File.WriteAllBytesAsync(dir.Resolve(relative), buffer.ToArray(), ct);
        return relative.Replace('\\', '/');
    }

    public string? Resolve(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath)) return null;
        var full = dir.Resolve(relativePath);
        return File.Exists(full) ? full : null;
    }

    /// <summary>İzin verilen küçük resim genişlikleri (istenen genişlik en yakın büyüğüne yuvarlanır; disk şişmesin).</summary>
    public static readonly int[] ThumbnailWidths = [160, 320, 640];

    private static readonly SemaphoreSlim ThumbLock = new(Environment.ProcessorCount);

    /// <summary>Bundan büyük görseller küçültülmez, asıl dosya sunulur (25 MP ≈ 100 MB bellek).</summary>
    private const long MaxDecodePixels = 25_000_000;

    public async Task<string?> ThumbnailAsync(int editionId, string? relativePath, int width, CancellationToken ct)
    {
        var source = Resolve(relativePath);
        if (source is null) return null;
        var w = ThumbnailWidths.FirstOrDefault(x => x >= width, ThumbnailWidths[^1]);
        var stamp = File.GetLastWriteTimeUtc(source).Ticks;
        var thumbDir = Path.Combine(dir.Covers, "thumbs");
        var target = Path.Combine(thumbDir, $"{editionId}-{w}-{stamp:x}.jpg");
        if (File.Exists(target)) return target;

        await ThumbLock.WaitAsync(ct);
        try
        {
            if (File.Exists(target)) return target;
            Directory.CreateDirectory(thumbDir);
            // Önce sadece boyutu oku: 5 MB'lık bir PNG 30.000×30.000 piksel olabilir; açmak gigabaytlarca bellek ister.
            using (var codec = SKCodec.Create(source))
            {
                if (codec is null) return source;
                var (ow, oh) = (codec.Info.Width, codec.Info.Height);
                if (ow <= w) return source; // zaten küçük
                if ((long)ow * oh > MaxDecodePixels) return source;
            }
            using var original = SKBitmap.Decode(source);
            if (original is null) return source;
            var h = (int)Math.Round(original.Height * (w / (double)original.Width));
            using var resized = original.Resize(new SKImageInfo(w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
            if (resized is null) return source;
            using var image = SKImage.FromBitmap(resized);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 82);
            var temp = target + ".tmp";
            await using (var fs = File.Create(temp)) data.SaveTo(fs);
            File.Move(temp, target, overwrite: true);
            // Aynı kapağın eski sürümlerinin küçük resimleri.
            foreach (var old in Directory.EnumerateFiles(thumbDir, $"{editionId}-{w}-*.jpg").Where(f => f != target)) TryDelete(old);
            return target;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Görüntü kütüphanesi yüklenemese (ör. eksik yerel kütüphane) ya da görsel bozuk olsa bile kapak gösterilsin.
            log.LogWarning(ex, "Küçük resim üretilemedi: {Edition}", editionId);
            return source;
        }
        finally
        {
            ThumbLock.Release();
        }
    }

    private void DeleteThumbnails(int editionId)
    {
        var thumbDir = Path.Combine(dir.Covers, "thumbs");
        if (!Directory.Exists(thumbDir)) return;
        foreach (var f in Directory.EnumerateFiles(thumbDir, $"{editionId}-*.jpg")) TryDelete(f);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Uzantıya değil içeriğin ilk baytlarına bakar.</summary>
    private static bool LooksLikeImage(byte[] b, string ext) => ext switch
    {
        ".jpg" => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
        ".png" => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        ".webp" => b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P',
        _ => false
    };
}
