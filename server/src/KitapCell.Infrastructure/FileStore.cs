using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using KitapCell.Domain;

namespace KitapCell.Infrastructure;

public sealed record StoredFile(string RelativePath, long SizeBytes, string Sha256, FileFormat Format);

/// <summary>
/// E-kitap dosyalarını içerik adresli saklar: files/ab/abcdef….epub. Aynı dosya iki kez yüklenirse
/// diskte bir kez durur. Tür uzantıdan değil içerikten anlaşılır.
/// </summary>
public sealed class FileStore(DataDirectory dir)
{
    public const long MaxBytes = 200L * 1024 * 1024;

    public async Task<StoredFile> SaveAsync(Stream content, CancellationToken ct)
    {
        var temp = Path.Combine(dir.Files, $".upload-{Guid.NewGuid():N}");
        try
        {
            long size = 0;
            string sha;
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, ct)) > 0)
                {
                    size += read;
                    if (size > MaxBytes) throw new InvalidDataException("Dosya en fazla 200 MB olabilir.");
                    hasher.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                sha = Convert.ToHexStringLower(hasher.GetHashAndReset());
            }

            var format = Detect(temp) ?? throw new InvalidDataException("Desteklenen biçimler: EPUB, PDF, MOBI/AZW3, FB2, CBZ.");
            var ext = FileFormats.Extension(format);
            var relative = $"files/{sha[..2]}/{sha}{ext}";
            var target = dir.Resolve(relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) File.Delete(temp);
            else File.Move(temp, target);
            return new StoredFile(relative, size, sha, format);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>
    /// KOReader'ın belge kimliği: dosyanın 0, 1 KB, 4 KB, 16 KB … (1024 &lt;&lt; 2i) konumlarından 1'er KB okunup MD5'lenir.
    /// (KOReader util.partialMD5 ile aynı; i = -1 için konum 0.)
    /// </summary>
    public static string PartialMd5(string path)
    {
        using var md5 = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.MD5);
        using var f = File.OpenRead(path);
        var buffer = new byte[1024];
        for (var i = -1; i <= 10; i++)
        {
            long offset = i < 0 ? 0 : 1024L << (2 * i);
            if (offset >= f.Length) break;
            f.Seek(offset, SeekOrigin.Begin);
            var read = f.Read(buffer, 0, buffer.Length);
            if (read <= 0) break;
            md5.AppendData(buffer, 0, read);
        }
        return Convert.ToHexStringLower(md5.GetHashAndReset());
    }

    public string? Resolve(string relativePath)
    {
        var full = dir.Resolve(relativePath);
        return File.Exists(full) ? full : null;
    }

    public void DeleteIfExists(string relativePath)
    {
        var full = dir.Resolve(relativePath);
        if (File.Exists(full)) File.Delete(full);
    }

    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".webp", ".gif", ".avif"];

    /// <summary>
    /// Biçim uzantıdan değil içerikten anlaşılır: PDF "%PDF-"; MOBI/AZW3 60. baytta "BOOKMOBI"; FB2 başında &lt;FictionBook;
    /// zip ise: mimetype = application/epub+zip → EPUB, içinde .fb2 → FBZ, çoğu resim → CBZ (çizgi roman).
    /// </summary>
    public static FileFormat? Detect(string path)
    {
        using var fs = File.OpenRead(path);
        var head = new byte[1024];
        var n = fs.Read(head, 0, head.Length);
        if (n < 5) return null;
        if (head.AsSpan(0, 5).SequenceEqual("%PDF-"u8)) return FileFormat.Pdf;
        if (n >= 68 && head.AsSpan(60, 8).SequenceEqual("BOOKMOBI"u8)) return FileFormat.Mobi;
        if (head[0] != (byte)'P' || head[1] != (byte)'K')
        {
            var text = Encoding.UTF8.GetString(head, 0, n);
            return text.Contains("<FictionBook", StringComparison.Ordinal) ? FileFormat.Fb2 : null;
        }

        fs.Position = 0;
        try
        {
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var mimetype = zip.GetEntry("mimetype");
            if (mimetype is not null)
            {
                using var reader = new StreamReader(mimetype.Open(), Encoding.ASCII);
                return reader.ReadToEnd().Trim() == "application/epub+zip" ? FileFormat.Epub : null;
            }
            var files = zip.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
            if (files.Any(e => e.FullName.EndsWith(".fb2", StringComparison.OrdinalIgnoreCase))) return FileFormat.Fbz;
            var images = files.Count(e => ImageExtensions.Any(x => e.FullName.EndsWith(x, StringComparison.OrdinalIgnoreCase)));
            return images > 0 && images * 2 >= files.Count ? FileFormat.Cbz : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
