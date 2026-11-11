using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KitapCell.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Tek kopya: ikinci açılış var olan pencereyi öne getirir.
        using var mutex = new Mutex(true, "KitapCell.Desktop.SingleInstance", out var first);
        if (!first)
        {
            NativeMethods.PostBroadcast();
            return;
        }
        ApplicationConfiguration.Initialize();
        using var app = new ShellContext();
        Application.Run(app);
    }
}

/// <summary>
/// Tepsi simgesi, pencere ve sunucu sürecinin yaşam döngüsü. Pencere kapatılınca program tepside
/// çalışmaya devam eder (ağdaki diğer cihazlar bağlı kalsın); "Çıkış" sunucuyu da kapatır.
/// </summary>
internal sealed class ShellContext : ApplicationContext
{
    private readonly ServerProcess _server = new();
    private readonly NotifyIcon _tray;
    private MainWindow? _window;

    public ShellContext()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("KitapCell'i aç", null, (_, _) => ShowWindow());
        menu.Items.Add("Tarayıcıda aç", null, (_, _) => OpenInBrowser());
        menu.Items.Add("Veri klasörünü aç", null, (_, _) => Process.Start(new ProcessStartInfo(ServerProcess.DataDir) { UseShellExecute = true }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => Quit());

        _tray = new NotifyIcon
        {
            Icon = AppIcon.Load(),
            Text = "KitapCell",
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.DoubleClick += (_, _) => ShowWindow();
        NativeMethods.ShowRequested += ShowWindow;

        _server.Failed += message => _tray.ShowBalloonTip(8000, "KitapCell", message, ToolTipIcon.Warning);
        _server.Start();
        ShowWindow();
    }

    private void ShowWindow()
    {
        if (_window is null || _window.IsDisposed)
        {
            _window = new MainWindow(_server);
            _window.FormClosing += (_, e) =>
            {
                if (e.CloseReason != CloseReason.UserClosing || _quitting) return;
                e.Cancel = true;
                _window.Hide();
                if (!_hintShown)
                {
                    _tray.ShowBalloonTip(4000, "KitapCell çalışmaya devam ediyor",
                        "Kapatmak için tepsideki simgeye sağ tıklayıp Çıkış'ı seçin.", ToolTipIcon.Info);
                    _hintShown = true;
                }
            };
        }
        _window.Show();
        if (_window.WindowState == FormWindowState.Minimized) _window.WindowState = FormWindowState.Normal;
        _window.Activate();
    }

    private bool _quitting;
    private bool _hintShown;

    private void OpenInBrowser() => Process.Start(new ProcessStartInfo(_server.BaseUrl) { UseShellExecute = true });

    private void Quit()
    {
        _quitting = true;
        _tray.Visible = false;
        _window?.Close();
        _server.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Dispose();
            _server.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class MainWindow : Form
{
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly Label _status = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Text = "KitapCell başlatılıyor…",
        ForeColor = Color.FromArgb(0xC3, 0xC8, 0xD1), Font = new Font("Segoe UI", 12f)
    };

    public MainWindow(ServerProcess server)
    {
        Text = "KitapCell";
        Icon = AppIcon.Load();
        BackColor = Color.FromArgb(0x0F, 0x11, 0x15);
        Width = 1280;
        Height = 820;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(420, 520);
        WindowPlacement.Restore(this);
        Controls.Add(_status);
        Load += async (_, _) => await InitAsync(server);
        FormClosing += (_, _) => WindowPlacement.Save(this);
        VisibleChanged += (_, _) => { if (!Visible) WindowPlacement.Save(this); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TitleBar.Apply(Handle, dark: true); // web arayüzü varsayılanı koyu; sayfa açılınca kendi temasını bildirir
    }

    private async Task InitAsync(ServerProcess server)
    {
        try
        {
            var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KitapCell.Desktop", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            _status.Text = "Microsoft Edge WebView2 bulunamadı. KitapCell tarayıcıda açılıyor…";
            await server.WaitUntilReadyAsync();
            Process.Start(new ProcessStartInfo(server.BaseUrl) { UseShellExecute = true });
            return;
        }

        // Web arayüzü tema değiştirince başlık çubuğu da aynı renge boyanır.
        _web.CoreWebView2.WebMessageReceived += (_, e) =>
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                if (doc.RootElement.TryGetProperty("type", out var t) && t.GetString() == "theme")
                {
                    var dark = doc.RootElement.GetProperty("theme").GetString() != "light";
                    TitleBar.Apply(Handle, dark);
                    BackColor = dark ? TitleBar.DarkBg : TitleBar.LightBg;
                }
            }
            catch (JsonException) { }
        };

        var settings = _web.CoreWebView2.Settings;
        settings.AreDevToolsEnabled = Debugger.IsAttached;
        settings.IsStatusBarEnabled = false;
        // Dış bağlantılar (ör. GitHub, kapak kaynağı) varsayılan tarayıcıda açılsın.
        _web.CoreWebView2.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (e.Uri.StartsWith(server.BaseUrl, StringComparison.OrdinalIgnoreCase))
                _web.CoreWebView2.Navigate(e.Uri);
            else
                Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
        };

        if (!await server.WaitUntilReadyAsync())
        {
            _status.Text = "Sunucu başlatılamadı. Ayrıntı: " + ServerProcess.LogPath;
            return;
        }
        Controls.Remove(_status);
        Controls.Add(_web);
        _web.CoreWebView2.Navigate(server.BaseUrl);
    }
}

/// <summary>KitapCell.Server.exe alt süreci: başlat, sağlığını bekle, beklenmedik kapanışta yeniden aç.</summary>
internal sealed class ServerProcess : IDisposable
{
    private Process? _process;
    private bool _disposed;
    private int _restarts;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };

    public event Action<string>? Failed;

    public static string DataDir =>
        Environment.GetEnvironmentVariable("KitapCell__DataDir")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KitapCell");

    public static string LogPath => Path.Combine(DataDir, "server.log");

    public string BaseUrl => $"http://127.0.0.1:{Port()}";

    private static int Port()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir, "server.json")));
            return doc.RootElement.TryGetProperty("port", out var p) ? p.GetInt32() : 5000;
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException) { return 5000; }
    }

    public void Start()
    {
        // Aynı veri klasörünü Windows servisi kullanıyorsa sunucu kilit yüzünden açılmaz;
        // o durumda zaten çalışan sunucuya bağlanırız.
        if (IsHealthy()) return;

        var exe = Path.Combine(AppContext.BaseDirectory, "KitapCell.Server.exe");
        if (!File.Exists(exe))
        {
            Failed?.Invoke("KitapCell.Server.exe bulunamadı; kurulum eksik olabilir.");
            return;
        }
        Directory.CreateDirectory(DataDir);
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["KitapCell__DataDir"] = DataDir;
        _process = Process.Start(psi);
        if (_process is null) return;

        var log = new StreamWriter(LogPath, append: false) { AutoFlush = true };
        _process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.WriteLine(e.Data); };
        _process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.WriteLine(e.Data); };
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        _process.EnableRaisingEvents = true;
        _process.Exited += (_, _) =>
        {
            lock (log) log.Dispose();
            if (_disposed) return;
            // Ayarlar'daki "Yeniden başlat" ya da geri yükleme sunucuyu durdurur; kabuk yeniden açar.
            if (++_restarts > 5)
            {
                Failed?.Invoke("Sunucu art arda kapandı. Ayrıntı: " + LogPath);
                return;
            }
            Thread.Sleep(800);
            Start();
        };
    }

    private bool IsHealthy()
    {
        try { return _http.GetAsync(BaseUrl + "/health").GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return false; }
    }

    public async Task<bool> WaitUntilReadyAsync()
    {
        for (var i = 0; i < 60; i++)
        {
            try
            {
                using var res = await _http.GetAsync(BaseUrl + "/health");
                if (res.IsSuccessStatusCode) { _restarts = 0; return true; }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            await Task.Delay(500);
        }
        return false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_process is { HasExited: false }) _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        _process?.Dispose();
        _http.Dispose();
    }
}

internal static class AppIcon
{
    public static Icon Load()
    {
        using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("KitapCell.Desktop.kitapcell.ico");
        return s is null ? SystemIcons.Application : new Icon(s);
    }
}

/// <summary>İkinci açılışın ilk kopyaya "pencereni göster" demesi için yayın mesajı.</summary>
internal static class NativeMethods
{
    private static readonly uint Message = RegisterWindowMessage("KitapCell.Desktop.Show");
    public static event Action? ShowRequested;

    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [System.Runtime.InteropServices.DllImport("user32")]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wparam, IntPtr lparam);

    public static void PostBroadcast() => PostMessage((IntPtr)0xffff, Message, IntPtr.Zero, IntPtr.Zero);

    static NativeMethods() => Application.AddMessageFilter(new Filter());

    private sealed class Filter : IMessageFilter
    {
        public bool PreFilterMessage(ref System.Windows.Forms.Message m)
        {
            if (m.Msg != Message) return false;
            ShowRequested?.Invoke();
            return true;
        }
    }
}

/// <summary>
/// Windows başlık çubuğunu uygulamanın arka plan rengine boyar (Windows 11: tam renk; Windows 10 20H1+:
/// koyu mod). Kendi çubuğunu çizmek yerine bu yol seçildi: küçült/büyüt/kapat, sürükleme, Snap düzenleri
/// ve erişilebilirlik Windows'ta kalır.
/// </summary>
internal static class TitleBar
{
    public static readonly Color DarkBg = Color.FromArgb(0x0F, 0x11, 0x15);
    public static readonly Color LightBg = Color.FromArgb(0xF6, 0xF7, 0xF9);

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [System.Runtime.InteropServices.DllImport("dwmapi")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Apply(IntPtr hwnd, bool dark)
    {
        var on = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref on, sizeof(int));
        var bg = ToColorRef(dark ? DarkBg : LightBg);
        var text = ToColorRef(dark ? Color.FromArgb(0xE6, 0xE9, 0xEE) : Color.FromArgb(0x15, 0x18, 0x1E));
        var border = ToColorRef(dark ? Color.FromArgb(0x26, 0x2A, 0x32) : Color.FromArgb(0xE3, 0xE6, 0xEB));
        // Windows 10'da bu öznitelikler yoktur; hata kodu döner, sessizce yok sayılır.
        DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref bg, sizeof(int));
        DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
        DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));
    }

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
}

/// <summary>Pencerenin konumu ve boyutu bir sonraki açılışta aynı olsun.</summary>
internal static class WindowPlacement
{
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KitapCell.Desktop", "window.json");

    private sealed record State(int X, int Y, int Width, int Height, bool Maximized);

    public static void Save(Form f)
    {
        try
        {
            var b = f.WindowState == FormWindowState.Normal ? f.Bounds : f.RestoreBounds;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new State(b.X, b.Y, b.Width, b.Height, f.WindowState == FormWindowState.Maximized)));
        }
        catch (IOException) { }
    }

    public static void Restore(Form f)
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var s = JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath));
            if (s is null || s.Width < 300 || s.Height < 300) return;
            var rect = new Rectangle(s.X, s.Y, s.Width, s.Height);
            // Ekran değiştiyse (ör. ikinci monitör çıkarıldı) pencere görünmez yerde açılmasın.
            if (!Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(rect))) return;
            f.StartPosition = FormStartPosition.Manual;
            f.Bounds = rect;
            if (s.Maximized) f.WindowState = FormWindowState.Maximized;
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
    }
}
