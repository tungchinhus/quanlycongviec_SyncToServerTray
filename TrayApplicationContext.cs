using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using syncToServer;

namespace SyncToServerTray;

/// <summary>
/// Ứng dụng chạy trên taskbar (system tray). Chuột phải: chọn folder đồng bộ, đồng bộ ngay, mở folder nguồn, thoát.
/// </summary>
public class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _menuSourcePath;
    private readonly ToolStripMenuItem _menuStatus;
    private readonly ToolStripMenuItem _menuStartStop;
    private readonly ToolStripMenuItem _menuInterval2;
    private readonly ToolStripMenuItem _menuInterval15;
    private readonly ToolStripMenuItem _menuInterval30;
    private readonly ToolStripMenuItem _menuInterval60;
    private System.Windows.Forms.Timer? _syncTimer;
    private SyncSettings _settings = new();
    private readonly string _appDir;
    private ILogger<SyncService>? _logger;
    private bool _isRunning = true; // Mac dinh service luon start
    private volatile bool _isSyncing;

    public TrayApplicationContext()
    {
        _appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        _trayIcon = new NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "Đồng bộ file lên server",
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => SyncNow();

        _menuSourcePath = new ToolStripMenuItem("(Chưa chọn folder)", null, (_, _) => { });
        _menuStatus = new ToolStripMenuItem("Trạng thái: Chưa chạy")
        {
            Enabled = false,
            Font = new System.Drawing.Font(System.Drawing.SystemFonts.MenuFont?.FontFamily ?? System.Drawing.FontFamily.GenericSansSerif, 8.5f)
        };
        _menuStartStop = new ToolStripMenuItem("Dừng", null, OnToggleStartStop);
        _menuInterval2 = new ToolStripMenuItem("2 phút", null, (_, _) => SetInterval(2));
        _menuInterval15 = new ToolStripMenuItem("15 phút", null, (_, _) => SetInterval(15));
        _menuInterval30 = new ToolStripMenuItem("30 phút", null, (_, _) => SetInterval(30));
        _menuInterval60 = new ToolStripMenuItem("1 tiếng", null, (_, _) => SetInterval(60));
        var menuInterval = new ToolStripMenuItem("Thời gian đồng bộ");
        menuInterval.DropDownItems.Add(_menuInterval2);
        menuInterval.DropDownItems.Add(_menuInterval15);
        menuInterval.DropDownItems.Add(_menuInterval30);
        menuInterval.DropDownItems.Add(_menuInterval60);
        var menu = new ContextMenuStrip();
        menu.Items.Add(_menuStatus);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_menuStartStop);
        menu.Items.Add(menuInterval);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Chọn folder đồng bộ...", null, OnSelectFolder));
        menu.Items.Add(_menuSourcePath);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Đồng bộ ngay", null, (_, _) => SyncNow()));
        menu.Items.Add(new ToolStripMenuItem("Mở folder nguồn", null, OnOpenSourceFolder));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Thoát", null, OnExit));
        menu.Opening += (_, _) => RefreshStatusDisplay();
        _trayIcon.ContextMenuStrip = menu;

        LoadSettings();
        StartSyncTimer();
    }

    private static Icon CreateTrayIcon()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "app.ico");
            if (File.Exists(path))
                return new Icon(path);
        }
        catch { }
        return SystemIcons.Application;
    }

    private void LoadSettings()
    {
        try
        {
            var configPath = Path.Combine(_appDir, "appsettings.json");
            if (!File.Exists(configPath))
            {
                _settings = new SyncSettings();
                _menuSourcePath.Text = "(Chưa có appsettings.json)";
                return;
            }

            var config = new ConfigurationBuilder()
                .SetBasePath(_appDir)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .Build();

            _settings = new SyncSettings();
            config.GetSection(SyncSettings.SectionName).Bind(_settings);
            SyncSettingsLoader.ApplyFromDatabaseAndSourcePath(_settings);

            if (!string.IsNullOrEmpty(_settings.SourcePath))
                _menuSourcePath.Text = "Folder: " + (_settings.SourcePath.Length > 40 ? "..." + _settings.SourcePath.Substring(_settings.SourcePath.Length - 37) : _settings.SourcePath);
            else
                _menuSourcePath.Text = "(Chưa chọn folder)";
        }
        catch (Exception ex)
        {
            _menuSourcePath.Text = "(Lỗi đọc cấu hình)";
            MessageBox.Show("Không đọc được cấu hình: " + ex.Message, "Đồng bộ file", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async void OnSelectFolder(object? sender, EventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Chọn thư mục cần đồng bộ lên server",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (!string.IsNullOrEmpty(_settings.SourcePath) && Directory.Exists(_settings.SourcePath))
            dlg.InitialDirectory = _settings.SourcePath;

        if (dlg.ShowDialog() != DialogResult.OK)
            return;

        var path = dlg.SelectedPath;
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            var configPath = Path.Combine(_appDir, "appsettings.json");
            if (!File.Exists(configPath))
            {
                MessageBox.Show("Không tìm thấy appsettings.json trong thư mục ứng dụng.", "Đồng bộ file", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var normalized = path.TrimEnd('\\');
            byte[] newJson;
            using (var stream = File.OpenRead(configPath))
            {
                var doc = await JsonDocument.ParseAsync(stream);
                using var ms = new MemoryStream();
                using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
                {
                    writer.WriteStartObject();
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        if (prop.Name.Equals("SyncSettings", StringComparison.OrdinalIgnoreCase))
                        {
                            writer.WritePropertyName(prop.Name);
                            writer.WriteStartObject();
                            bool wroteSourcePath = false;
                            foreach (var syncProp in prop.Value.EnumerateObject())
                            {
                                writer.WritePropertyName(syncProp.Name);
                                if (syncProp.Name.Equals("SourcePath", StringComparison.OrdinalIgnoreCase))
                                {
                                    writer.WriteStringValue(normalized);
                                    wroteSourcePath = true;
                                }
                                else
                                    syncProp.Value.WriteTo(writer);
                            }
                            if (!wroteSourcePath)
                            {
                                writer.WritePropertyName("SourcePath");
                                writer.WriteStringValue(normalized);
                            }
                            writer.WriteEndObject();
                        }
                        else
                            prop.WriteTo(writer);
                    }
                    writer.WriteEndObject();
                }
                newJson = ms.ToArray();
            }
            await File.WriteAllBytesAsync(configPath, newJson);
            _settings.SourcePath = path;
            _menuSourcePath.Text = "Folder: " + (path.Length > 40 ? "..." + path.Substring(Math.Max(0, path.Length - 37)) : path);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Không lưu được đường dẫn: " + ex.Message, "Đồng bộ file", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnOpenSourceFolder(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_settings.SourcePath) || !Directory.Exists(_settings.SourcePath))
        {
            MessageBox.Show("Chưa chọn folder hoặc folder không tồn tại.", "Đồng bộ file", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            System.Diagnostics.Process.Start("explorer.exe", _settings.SourcePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Không mở được folder: " + ex.Message, "Đồng bộ file", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void StartSyncTimer()
    {
        _syncTimer?.Stop();
        _syncTimer?.Dispose();
        int minutes = _settings.IntervalMinutes <= 0 ? 2 : _settings.IntervalMinutes;
        _syncTimer = new System.Windows.Forms.Timer { Interval = minutes * 60 * 1000 };
        _syncTimer.Tick += (_, _) => SyncNow();
        _syncTimer.Start();
    }

    private void UpdateStatus(string text)
    {
        void Set()
        {
            const int maxLen = 120;
            _menuStatus.Text = text.Length > maxLen ? text.Substring(0, maxLen - 3) + "..." : text;
        }
        if (_trayIcon.ContextMenuStrip?.InvokeRequired == true)
            _trayIcon.ContextMenuStrip.BeginInvoke(Set);
        else
            Set();
    }

    private void RefreshStatusDisplay()
    {
        _menuStartStop.Text = _isRunning ? "Dừng" : "Bắt đầu";
        _menuInterval2.Checked = _settings.IntervalMinutes == 2;
        _menuInterval15.Checked = _settings.IntervalMinutes == 15;
        _menuInterval30.Checked = _settings.IntervalMinutes == 30;
        _menuInterval60.Checked = _settings.IntervalMinutes == 60;
    }

    private async void SetInterval(int minutes)
    {
        _settings.IntervalMinutes = minutes;
        try
        {
            await SaveIntervalToConfigAsync(minutes);
            if (_isRunning)
                StartSyncTimer();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Không lưu được cấu hình: " + ex.Message, "Đồng bộ file", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task SaveIntervalToConfigAsync(int minutes)
    {
        var configPath = Path.Combine(_appDir, "appsettings.json");
        if (!File.Exists(configPath)) return;
        byte[] newJson;
        using (var stream = File.OpenRead(configPath))
        {
            var doc = await JsonDocument.ParseAsync(stream);
            using var ms = new MemoryStream();
            using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Name.Equals("SyncSettings", StringComparison.OrdinalIgnoreCase))
                    {
                        writer.WritePropertyName(prop.Name);
                        writer.WriteStartObject();
                        foreach (var syncProp in prop.Value.EnumerateObject())
                        {
                            writer.WritePropertyName(syncProp.Name);
                            if (syncProp.Name.Equals("IntervalMinutes", StringComparison.OrdinalIgnoreCase))
                                writer.WriteNumberValue(minutes);
                            else
                                syncProp.Value.WriteTo(writer);
                        }
                        writer.WriteEndObject();
                    }
                    else
                        prop.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            newJson = ms.ToArray();
        }
        await File.WriteAllBytesAsync(configPath, newJson);
    }

    private void OnToggleStartStop(object? sender, EventArgs e)
    {
        _isRunning = !_isRunning;
        if (_isRunning)
        {
            StartSyncTimer();
            _menuStartStop.Text = "Dừng";
        }
        else
        {
            _syncTimer?.Stop();
            _menuStartStop.Text = "Bắt đầu";
        }
    }

    private void SyncNow()
    {
        if (_isSyncing)
        {
            UpdateStatus("Trạng thái: Đang đồng bộ, vui lòng đợi...");
            return;
        }
        if (string.IsNullOrWhiteSpace(_settings.SourcePath))
        {
            UpdateStatus("Trạng thái: Chưa chọn folder (Chọn folder đồng bộ...)");
            return;
        }

        _isSyncing = true;
        UpdateStatus("Trạng thái: Đang đồng bộ...");

        Task.Run(async () =>
        {
            try
            {
                var logFactory = LoggerFactory.Create(b => b.AddConsole().SetMinimumLevel(LogLevel.Warning));
                _logger = logFactory.CreateLogger<SyncService>();
                var networkShare = new NetworkShareAccess();
                var syncService = new SyncService(_logger, Options.Create(_settings), networkShare);
                var (ok, errMsg) = await syncService.SyncAsync();
                var time = DateTime.Now.ToString("HH:mm");
                var status = ok
                    ? $"Trạng thái: Lúc {time} - Đồng bộ xong."
                    : $"Trạng thái: Lúc {time} - {errMsg ?? "Lỗi."}";
                UpdateStatus(status);
            }
            catch (Exception ex)
            {
                var time = DateTime.Now.ToString("HH:mm");
                var msg = ex.Message.Length > 50 ? ex.Message.Substring(0, 47) + "..." : ex.Message;
                UpdateStatus($"Trạng thái: Lúc {time} - Lỗi: {msg}");
            }
            finally
            {
                _isSyncing = false;
            }
        });
    }

    private void OnExit(object? sender, EventArgs e)
    {
        _syncTimer?.Stop();
        _syncTimer?.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Application.Exit();
    }
}
