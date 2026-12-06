using SkiaSharp;

namespace KitapCell.Infrastructure;

/// <summary>Kurum logosu ve vurgu rengi yönetimi.</summary>
public sealed class BrandingStore(DataDirectory dir)
{
    public const long MaxLogoBytes = 2 * 1024 * 1024;
    private const long MaxDecodePixels = 25_000_000;
    private const int MaxDimension = 512;

    public static readonly string[] ValidAccents = ["blue", "emerald", "teal", "amber", "rose", "violet"];

    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp"
    };

    public static bool IsValidAccent(string? accent) =>
        accent is not null && ValidAccents.Contains(accent, StringComparer.Ordinal);

    public static string NormalizeAccent(string? accent) =>
        IsValidAccent(accent) ? accent! : "blue";

    public string? ResolveLogo()
    {
        if (!Directory.Exists(dir.Branding)) return null;
        return Directory.EnumerateFiles(dir.Branding, "logo.*")
            .FirstOrDefault(f => Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg" or ".webp");
    }

    public bool HasLogo => ResolveLogo() is not null;

    public string? LogoStamp() =>
        ResolveLogo() is { } full ? File.GetLastWriteTimeUtc(full).Ticks.ToString("x") : null;

    public async Task<string> SaveLogoAsync(Stream content, string contentType, CancellationToken ct)
    {
        if (!Extensions.TryGetValue(contentType, out var ext))
            throw new InvalidDataException("Logo JPEG, PNG veya WebP olmalı.");

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxLogoBytes) throw new InvalidDataException("Logo en fazla 2 MB olabilir.");
            buffer.Write(chunk, 0, read);
        }
        var raw = buffer.ToArray();
        if (raw.Length < 64 || !LooksLikeImage(raw, ext))
            throw new InvalidDataException("Geçersiz görsel dosyası.");

        byte[] outputBytes = raw;
        var outExt = ext;
        using (var data = SKData.CreateCopy(raw))
        using (var codec = SKCodec.Create(data))
        {
            if (codec is null) throw new InvalidDataException("Görsel okunamadı.");
            var (ow, oh) = (codec.Info.Width, codec.Info.Height);
            if (ow <= 0 || oh <= 0 || (long)ow * oh > MaxDecodePixels)
                throw new InvalidDataException("Görsel boyutları çok büyük.");
            if (ow > MaxDimension || oh > MaxDimension)
            {
                var scale = Math.Min(MaxDimension / (double)ow, MaxDimension / (double)oh);
                var nw = Math.Max(1, (int)Math.Round(ow * scale));
                var nh = Math.Max(1, (int)Math.Round(oh * scale));
                using var bmp = SKBitmap.Decode(data);
                if (bmp is not null)
                {
                    using var resized = bmp.Resize(new SKImageInfo(nw, nh), new SKSamplingOptions(SKCubicResampler.Mitchell));
                    if (resized is not null)
                    {
                        using var img = SKImage.FromBitmap(resized);
                        using var encoded = img.Encode(SKEncodedImageFormat.Png, 90);
                        outputBytes = encoded.ToArray();
                        outExt = ".png";
                    }
                }
            }
        }

        DeleteLogo();
        Directory.CreateDirectory(dir.Branding);
        var rel = $"branding/logo{outExt}";
        await File.WriteAllBytesAsync(dir.Resolve(rel), outputBytes, ct);
        return rel;
    }

    public void DeleteLogo()
    {
        if (!Directory.Exists(dir.Branding)) return;
        foreach (var f in Directory.EnumerateFiles(dir.Branding, "logo.*"))
        {
            try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static bool LooksLikeImage(byte[] b, string ext) => ext switch
    {
        ".jpg" => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
        ".png" => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        ".webp" => b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P',
        _ => false
    };
}
