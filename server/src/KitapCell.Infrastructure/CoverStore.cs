using KitapCell.Application.Catalog;
using Microsoft.Extensions.Logging;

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

    public async Task<string?> DownloadAsync(int editionId, string url, CancellationToken ct)
    {
        if (!IsAllowedUrl(url)) return null;
        try
        {
            using var res = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!res.IsSuccessStatusCode) return null;
            var type = res.Content.Headers.ContentType?.MediaType ?? "";
            if (res.Content.Headers.ContentLength is > MaxBytes) return null;
            await using var stream = await res.Content.ReadAsStreamAsync(ct);
            return await SaveAsync(editionId, stream, type, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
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

    /// <summary>Uzantıya değil içeriğin ilk baytlarına bakar.</summary>
    private static bool LooksLikeImage(byte[] b, string ext) => ext switch
    {
        ".jpg" => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
        ".png" => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        ".webp" => b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P',
        _ => false
    };
}
