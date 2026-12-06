namespace KitapCell.Infrastructure;

public sealed class KitapCellOptions
{
    public const string Section = "KitapCell";

    /// <summary>Veri klasörü. Boşsa çalışma biçimine göre varsayılan seçilir.</summary>
    public string? DataDir { get; set; }
    public bool BehindProxy { get; set; }
    public string[]? TrustedProxies { get; set; }
    public string[]? TrustedNetworks { get; set; }
    public bool EnableOpenApi { get; set; }
}

/// <summary>
/// Veri klasörü düzeni. Program klasörüne asla yazılmaz (v1'deki Program Files sorunu).
/// </summary>
public sealed class DataDirectory
{
    public string Root { get; }
    public string DatabasePath => Path.Combine(Root, "kitapcell.db");
    public string Covers => Path.Combine(Root, "covers");
    public string Files => Path.Combine(Root, "files");
    public string Avatars => Path.Combine(Root, "avatars");
    public string Keys => Path.Combine(Root, "keys");
    public string Backups => Path.Combine(Root, "backups");
    public string Branding => Path.Combine(Root, "branding");
    /// <summary>İzlenen klasör: buraya konan e-kitaplar kataloğa kendiliğinden eklenir.</summary>
    public string Import => Path.Combine(Root, "ice-aktar");
    public string LockFile => Path.Combine(Root, "kitapcell.lock");

    public DataDirectory(string root)
    {
        Root = Path.GetFullPath(root);
        foreach (var dir in new[] { Root, Covers, Files, Avatars, Keys, Backups, Branding, Import })
            Directory.CreateDirectory(dir);
    }

    public static string DefaultRoot(bool runningAsService)
    {
        if (OperatingSystem.IsWindows())
        {
            var baseDir = runningAsService
                ? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(baseDir, "KitapCell");
        }

        // Docker / Linux: /data bağlanmışsa onu kullan.
        return Directory.Exists("/data") ? "/data" : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitapcell");
    }

    /// <summary>Göreli yolu veri klasörü içinde güvenle çözer (dışarı taşmayı engeller).</summary>
    public string Resolve(string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(Root, relativePath));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Yol veri klasörünün dışına çıkıyor.");
        return full;
    }
}

/// <summary>
/// Aynı veri klasörünü iki süreç (ör. masaüstü + servis) aynı anda açamasın diye kilit.
/// </summary>
public sealed class DataDirectoryLock : IDisposable
{
    private readonly FileStream _stream;

    private DataDirectoryLock(FileStream stream) => _stream = stream;

    public static DataDirectoryLock Acquire(DataDirectory dir)
    {
        try
        {
            var stream = new FileStream(dir.LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            stream.SetLength(0);
            using (var w = new StreamWriter(stream, leaveOpen: true))
                w.Write($"{Environment.ProcessId}");
            return new DataDirectoryLock(stream);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                $"Veri klasörü başka bir KitapCell tarafından kullanılıyor: {dir.Root}", ex);
        }
    }

    public void Dispose() => _stream.Dispose();
}
