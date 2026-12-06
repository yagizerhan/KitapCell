using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace KitapCell.Infrastructure;

public sealed record BackupInfo(string Name, long SizeBytes, DateTimeOffset CreatedAt, string Kind);

/// <summary>
/// Veri klasörünün yedeği: veritabanının tutarlı anlık görüntüsü (<c>VACUUM INTO</c>) + kapaklar + e-kitap dosyaları,
/// tek bir zip içinde. Oturum anahtarları (keys/) bilerek yedeğe girmez: yedek başka bir yere sızarsa
/// oturum çerezi üretilemesin. Geri yüklemeden sonra herkes yeniden giriş yapar.
///
/// Geri yükleme çalışan veritabanının altından dosya değiştirmemek için iki adımlıdır:
/// zip doğrulanıp <c>restore-pending/</c> klasörüne açılır, sunucu bir sonraki açılışta veritabanını
/// açmadan önce <see cref="ApplyPendingRestore"/> ile yerine koyar (eski hâlin de yedeği alınır).
/// </summary>
public sealed class BackupService(DataDirectory dir, TimeProvider clock)
{
    public const string ManifestName = "kitapcell-backup.json";
    public const long MaxRestoreBytes = 10L * 1024 * 1024 * 1024;
    public const int MaxRestoreEntries = 100_000;
    private const string DbEntry = "kitapcell.db";
    private static readonly string[] Folders = ["covers", "files", "avatars", "branding"];
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public string PendingRestoreDir => Path.Combine(dir.Root, "restore-pending");

    public IReadOnlyList<BackupInfo> List() =>
        new DirectoryInfo(dir.Backups).EnumerateFiles("kitapcell-*.zip")
            .OrderByDescending(f => f.CreationTimeUtc)
            .Select(f => new BackupInfo(f.Name, f.Length, new DateTimeOffset(f.CreationTimeUtc, TimeSpan.Zero), KindOf(f.Name)))
            .ToList();

    /// <summary>Ad doğrulanmış yedeğin tam yolu; yoksa null. Yol enjeksiyonuna karşı sadece listedeki adlar kabul edilir.</summary>
    public string? Resolve(string name)
    {
        if (name.Contains('/') || name.Contains('\\') || !name.StartsWith("kitapcell-") || !name.EndsWith(".zip")) return null;
        var full = Path.Combine(dir.Backups, name);
        return File.Exists(full) ? full : null;
    }

    public bool Delete(string name)
    {
        var full = Resolve(name);
        if (full is null) return false;
        File.Delete(full);
        return true;
    }

    /// <param name="kind">manual, auto veya pre-update; dosya adına yazılır.</param>
    public async Task<BackupInfo> CreateAsync(string kind = "manual", CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var stamp = clock.GetUtcNow().ToLocalTime().ToString("yyyyMMdd-HHmmss");
            var name = $"kitapcell-{stamp}-{kind}.zip";
            var target = Path.Combine(dir.Backups, name);
            var tmpDb = Path.Combine(dir.Backups, $".snapshot-{Guid.NewGuid():N}.db");
            var tmpZip = target + ".partial";
            try
            {
                await using (var conn = new SqliteConnection($"Data Source={dir.DatabasePath};Mode=ReadOnly;Pooling=False"))
                {
                    await conn.OpenAsync(ct);
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = "VACUUM INTO $path";
                    cmd.Parameters.AddWithValue("$path", tmpDb);
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                await using (var fs = new FileStream(tmpZip, FileMode.Create, FileAccess.Write))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    var manifest = zip.CreateEntry(ManifestName, CompressionLevel.Optimal);
                    await using (var m = manifest.Open())
                        await JsonSerializer.SerializeAsync(m, new BackupManifest(1, clock.GetUtcNow(),
                            typeof(BackupService).Assembly.GetName().Version?.ToString(3) ?? "?", kind), cancellationToken: ct);

                    zip.CreateEntryFromFile(tmpDb, DbEntry, CompressionLevel.Optimal);
                    foreach (var folder in Folders)
                    {
                        var root = Path.Combine(dir.Root, folder);
                        if (!Directory.Exists(root)) continue;
                        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                        {
                            var rel = Path.GetRelativePath(dir.Root, file).Replace('\\', '/');
                            // Küçük resimler yeniden üretilebilir; yedeği büyütmesin.
                            if (rel.StartsWith("covers/thumbs/", StringComparison.Ordinal)) continue;
                            // Kapak ve e-kitaplar zaten sıkıştırılmış; tekrar sıkıştırmak sadece yavaşlatır.
                            zip.CreateEntryFromFile(file, rel, CompressionLevel.NoCompression);
                        }
                    }
                }
                File.Move(tmpZip, target, overwrite: true);
                var info = new FileInfo(target);
                return new BackupInfo(name, info.Length, clock.GetUtcNow(), kind);
            }
            finally
            {
                TryDelete(tmpDb);
                TryDelete(tmpZip);
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Aynı türden en yeni <paramref name="keep"/> yedek kalır, eskiler silinir.</summary>
    public void Prune(string kind, int keep)
    {
        foreach (var old in List().Where(b => b.Kind == kind).Skip(keep))
            TryDelete(Path.Combine(dir.Backups, old.Name));
    }

    /// <summary>
    /// Yüklenen yedeği doğrular ve bekleyen geri yükleme olarak açar. Geçersizse <see cref="InvalidDataException"/>.
    /// </summary>
    public async Task StageRestoreAsync(Stream zipStream, CancellationToken ct = default, long maxTotalBytes = MaxRestoreBytes)
    {
        var staging = PendingRestoreDir + ".tmp";
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        Directory.CreateDirectory(staging);
        try
        {
            using var zip = new ZipArchive(zipStream, ZipArchiveMode.Read);
            if (zip.GetEntry(ManifestName) is null || zip.GetEntry(DbEntry) is null)
                throw Fail("Bu dosya bir KitapCell yedeği değil.");

            var stagingRoot = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
            var entryCount = 0;
            long totalBytes = 0;
            var buffer = new byte[81920];
            foreach (var entry in zip.Entries)
            {
                if (++entryCount > MaxRestoreEntries)
                    throw Fail("Yedekte çok fazla dosya var.");
                if (entry.FullName.EndsWith('/')) continue;
                var allowed = entry.FullName == ManifestName || entry.FullName == DbEntry
                              || Folders.Any(f => entry.FullName.StartsWith(f + "/", StringComparison.Ordinal));
                if (!allowed) continue;
                // Zip Slip: "../" ile veri klasörü dışına yazmayı engelle.
                var dest = Path.GetFullPath(Path.Combine(staging, entry.FullName));
                if (!dest.StartsWith(stagingRoot, StringComparison.OrdinalIgnoreCase))
                    throw Fail("Yedekte geçersiz dosya yolu var.");
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                await using var src = entry.Open();
                await using var dst = File.Create(dest);
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    totalBytes += read;
                    if (totalBytes > maxTotalBytes)
                        throw Fail("Yedek dosyası izin verilen boyut sınırını aşıyor.");
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }

            // Veritabanı gerçekten açılabiliyor mu?
            await using (var conn = new SqliteConnection($"Data Source={Path.Combine(staging, DbEntry)};Mode=ReadOnly;Pooling=False"))
            {
                await conn.OpenAsync(ct);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA integrity_check";
                var result = (string?)await cmd.ExecuteScalarAsync(ct);
                if (result != "ok") throw Fail("Yedekteki veritabanı bozuk.");
            }

            if (Directory.Exists(PendingRestoreDir)) Directory.Delete(PendingRestoreDir, true);
            Directory.Move(staging, PendingRestoreDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or SqliteException)
        {
            TryDeleteDir(staging);
            if (ex.Data.Contains(OwnMessage)) throw;
            throw new InvalidDataException("Yedek dosyası okunamadı.", ex);
        }
    }

    public bool HasPendingRestore => Directory.Exists(PendingRestoreDir);

    public void CancelPendingRestore() => TryDeleteDir(PendingRestoreDir);

    /// <summary>
    /// Açılışta, veritabanı açılmadan önce çağrılır. Bekleyen geri yükleme varsa mevcut hâli
    /// <c>backups/before-restore-*</c> klasörüne taşır ve yedeği yerine koyar. Uygulandıysa true.
    /// </summary>
    public static bool ApplyPendingRestore(DataDirectory dir)
    {
        var pending = Path.Combine(dir.Root, "restore-pending");
        if (!File.Exists(Path.Combine(pending, DbEntry))) return false;

        var keep = Path.Combine(dir.Backups, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(keep);
        foreach (var f in new[] { dir.DatabasePath, dir.DatabasePath + "-wal", dir.DatabasePath + "-shm" })
            if (File.Exists(f)) File.Move(f, Path.Combine(keep, Path.GetFileName(f)));
        foreach (var folder in Folders)
        {
            var current = Path.Combine(dir.Root, folder);
            if (Directory.Exists(current)) Directory.Move(current, Path.Combine(keep, folder));
            var restored = Path.Combine(pending, folder);
            if (Directory.Exists(restored)) Directory.Move(restored, current);
            else Directory.CreateDirectory(current);
        }
        File.Move(Path.Combine(pending, DbEntry), dir.DatabasePath);
        Directory.Delete(pending, true);
        PruneBeforeRestore(dir, keep: 3);
        return true;
    }

    private static void PruneBeforeRestore(DataDirectory dir, int keep)
    {
        foreach (var old in new DirectoryInfo(dir.Backups).EnumerateDirectories("before-restore-*")
            .OrderByDescending(d => d.Name, StringComparer.Ordinal)
            .Skip(keep))
            TryDeleteDir(old.FullName);
    }

    private const string OwnMessage = "kitapcell";

    private static InvalidDataException Fail(string message)
    {
        var ex = new InvalidDataException(message);
        ex.Data[OwnMessage] = true;
        return ex;
    }

    private static string KindOf(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem.EndsWith("-pre-update", StringComparison.Ordinal)) return "pre-update";
        var dash = stem.LastIndexOf('-');
        return dash > 0 ? stem[(dash + 1)..] : "manual";
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
    }

    private static void TryDeleteDir(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (IOException) { }
    }

    private sealed record BackupManifest(int Format, DateTimeOffset CreatedAt, string Version, string Kind);
}
