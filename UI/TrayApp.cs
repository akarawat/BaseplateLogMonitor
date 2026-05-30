using BaseplateLogMonitor.Models;
using BaseplateLogMonitor.Services;

namespace BaseplateLogMonitor.UI;

/// <summary>
/// System Tray application.
/// - Runs hidden, shows icon in notification area
/// - Right-click menu: Open Status, Open Log Folder, Exit
/// - Status popup shows last cycle info + DB connection state
/// </summary>
public class TrayApp : ApplicationContext
{
    private readonly NotifyIcon     _trayIcon;
    private readonly AppConfig      _cfg;
    private readonly AppLogger      _log;
    private readonly MonitorService _monitor;

    private StatusForm? _statusForm;

    public TrayApp(AppConfig cfg, AppLogger log, MonitorService monitor)
    {
        _cfg     = cfg;
        _log     = log;
        _monitor = monitor;

        // ── Tray icon ─────────────────────────────────────────
        _trayIcon = new NotifyIcon
        {
            Text    = "Baseplate Log Monitor",
            Visible = true,
            Icon    = LoadIcon(),
        };

        // Context menu
        var menu = new ContextMenuStrip();
        menu.Items.Add("📊 Open Status",      null, OnOpenStatus);
        menu.Items.Add("📁 Open Log Folder",  null, OnOpenLogFolder);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("❌ Exit",              null, OnExit);

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick     += OnOpenStatus;

        // ── Subscribe to monitor events ───────────────────────
        _monitor.CycleCompleted += OnCycleCompleted;

        // ── Start monitoring ──────────────────────────────────
        _monitor.Start();
        _log.Info("TrayApp started.");
    }

    // ── Event handlers ────────────────────────────────────────

    private void OnCycleCompleted()
    {
        // Update tooltip on tray icon (must be on UI thread)
        _trayIcon.BeginInvoke(() =>
        {
            string db    = _monitor.DbConnected ? "✔ DB OK" : "✘ DB Offline";
            string tip   = $"Baseplate Monitor | {db}\n" +
                           $"Last: {_monitor.LastCycleAt:HH:mm:ss}\n" +
                           $"Status: {_monitor.LastCycleStatus}";

            // NotifyIcon.Text max = 63 chars, use BalloonTip for longer
            _trayIcon.Text = "Baseplate Log Monitor";

            // Update open status form if visible
            _statusForm?.RefreshData(_monitor);
        });
    }

    private void OnOpenStatus(object? sender, EventArgs e)
    {
        if (_statusForm is null || _statusForm.IsDisposed)
        {
            _statusForm = new StatusForm(_cfg, _monitor);
            _statusForm.Show();
        }
        else
        {
            _statusForm.BringToFront();
            _statusForm.WindowState = FormWindowState.Normal;
        }
    }

    private void OnOpenLogFolder(object? sender, EventArgs e)
    {
        try
        {
            if (Directory.Exists(_cfg.AppLogFolder))
                System.Diagnostics.Process.Start("explorer.exe", _cfg.AppLogFolder);
            else
                MessageBox.Show($"Log folder not found:\n{_cfg.AppLogFolder}",
                    "Baseplate Monitor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            _log.Error("OnOpenLogFolder", ex);
        }
    }

    private void OnExit(object? sender, EventArgs e)
    {
        _monitor.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Application.Exit();
    }

    // ── Icon ──────────────────────────────────────────────────

    private static Icon LoadIcon()
    {
        // Try to load embedded icon; fall back to system icon
        try
        {
            string iconPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "Resources", "app.ico");
            if (File.Exists(iconPath))
                return new Icon(iconPath);
        }
        catch { }

        return SystemIcons.Application;
    }
}
