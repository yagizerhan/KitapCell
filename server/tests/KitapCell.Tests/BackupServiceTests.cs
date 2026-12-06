using System.IO.Compression;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

public sealed class BackupServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kc-backup-" + Guid.NewGuid().ToString("N"));
    private readonly DataDirectory _dir;
    private readonly BackupService _sut;

    public BackupServiceTests()
    {
        _dir = new DataDirectory(_root);
        _sut = new BackupService(_dir, TimeProvider.System);
    }

    private KitapCellDbContext Open() =>
        new(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite($"Data Source={_dir.DatabasePath};Pooling=False").Options);

    private async Task SeedAsync(string categoryName)
    {
        await using var db = Open();
        await db.Database.MigrateAsync();
        db.Categories.Add(new Category { Name = categoryName });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Backup_and_restore_round_trip()
    {
        await SeedAsync("Yedekten önce");
        await File.WriteAllTextAsync(Path.Combine(_dir.Covers, "1.jpg"), "kapak");

        var backup = await _sut.CreateAsync();
        Assert.Contains(_sut.List(), b => b.Name == backup.Name && b.Kind == "manual");

        // Yedekten sonra veri değişsin.
        await SeedAsync("Yedekten sonra");
        File.Delete(Path.Combine(_dir.Covers, "1.jpg"));

        await using (var zip = File.OpenRead(_sut.Resolve(backup.Name)!))
            await _sut.StageRestoreAsync(zip);
        Assert.True(_sut.HasPendingRestore);

        SqliteConnection.ClearAllPools();
        Assert.True(BackupService.ApplyPendingRestore(_dir));
        Assert.False(_sut.HasPendingRestore);

        await using var db = Open();
        var names = await db.Categories.Select(c => c.Name).ToListAsync();
        Assert.Contains("Yedekten önce", names);
        Assert.DoesNotContain("Yedekten sonra", names);
        Assert.True(File.Exists(Path.Combine(_dir.Covers, "1.jpg")));
        Assert.Single(Directory.GetDirectories(_dir.Backups, "before-restore-*"));
    }

    [Fact]
    public async Task Rejects_zip_that_is_not_a_backup()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry("merhaba.txt");
        ms.Position = 0;
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => _sut.StageRestoreAsync(ms));
        Assert.Equal("Bu dosya bir KitapCell yedeği değil.", ex.Message);
        Assert.False(_sut.HasPendingRestore);
    }

    [Fact]
    public async Task Rejects_garbage_file()
    {
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => _sut.StageRestoreAsync(new MemoryStream("zip değil"u8.ToArray())));
        Assert.Equal("Yedek dosyası okunamadı.", ex.Message);
    }

    [Fact]
    public async Task Rejects_path_traversal_entries()
    {
        await SeedAsync("X");
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry(BackupService.ManifestName);
            zip.CreateEntryFromFile(_dir.DatabasePath, "kitapcell.db");
            using var w = new StreamWriter(zip.CreateEntry("covers/../../kaçak.txt").Open());
            w.Write("x");
        }
        ms.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => _sut.StageRestoreAsync(ms));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_root)!, "kaçak.txt")));
    }

    [Fact]
    public void Resolve_rejects_names_outside_backup_folder()
    {
        Assert.Null(_sut.Resolve("../kitapcell.db"));
        Assert.Null(_sut.Resolve("kitapcell-..\\x.zip"));
        Assert.Null(_sut.Resolve("baska.zip"));
    }

    [Fact]
    public async Task Rejects_restore_exceeding_total_uncompressed_limit()
    {
        await SeedAsync("X");
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry(BackupService.ManifestName);
            zip.CreateEntryFromFile(_dir.DatabasePath, "kitapcell.db");
            using var w = new StreamWriter(zip.CreateEntry("covers/big.jpg").Open());
            w.Write(new string('A', 4096));
        }
        ms.Position = 0;
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => _sut.StageRestoreAsync(ms, CancellationToken.None, maxTotalBytes: 1024));
        Assert.Equal("Yedek dosyası izin verilen boyut sınırını aşıyor.", ex.Message);
    }

    [Fact]
    public async Task Prunes_old_before_restore_directories_keeping_latest_three()
    {
        await SeedAsync("İlk");
        var backup = await _sut.CreateAsync();
        foreach (var stamp in new[] { "20260101-000001", "20260101-000002", "20260101-000003" })
            Directory.CreateDirectory(Path.Combine(_dir.Backups, $"before-restore-{stamp}"));

        await using (var zip = File.OpenRead(_sut.Resolve(backup.Name)!))
            await _sut.StageRestoreAsync(zip);
        SqliteConnection.ClearAllPools();
        Assert.True(BackupService.ApplyPendingRestore(_dir));

        var remaining = Directory.GetDirectories(_dir.Backups, "before-restore-*");
        Assert.Equal(3, remaining.Length);
        Assert.False(Directory.Exists(Path.Combine(_dir.Backups, "before-restore-20260101-000001")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }
}
