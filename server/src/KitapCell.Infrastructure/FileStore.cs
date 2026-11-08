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

            var format = Detect(temp) ?? throw new InvalidDataException("Sadece EPUB ve PDF dosyaları yüklenebilir.");
            var ext = format == FileFormat.Epub ? ".epub" : ".pdf";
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

    /// <summary>PDF "%PDF-" ile başlar; EPUB, ilk girdisi "mimetype" = application/epub+zip olan bir zip'tir.</summary>
    public static FileFormat? Detect(string path)
    {
        using var fs = File.OpenRead(path);
        Span<byte> head = stackalloc byte[5];
        if (fs.Read(head) < 5) return null;
        if (head.SequenceEqual("%PDF-"u8)) return FileFormat.Pdf;
        if (head[0] != (byte)'P' || head[1] != (byte)'K') return null;

        fs.Position = 0;
        try
        {
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
            var mimetype = zip.GetEntry("mimetype");
            if (mimetype is null) return null;
            using var reader = new StreamReader(mimetype.Open(), Encoding.ASCII);
            return reader.ReadToEnd().Trim() == "application/epub+zip" ? FileFormat.Epub : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
