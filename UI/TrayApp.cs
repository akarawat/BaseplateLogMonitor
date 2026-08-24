using BaseplateLogMonitor.Models;
using BaseplateLogMonitor.Services;

namespace BaseplateLogMonitor.UI;

/// <summary>
/// System Tray application.
/// - Runs hidden, shows icon in notification area
/// - Right-click menu: Open Status, Open Log Folder, Exit
/// - Uses a hidden Form as the ISynchronizeInvoke target for thread-safe UI updates
/// </summary>
public class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly AppConfig _cfg;
    private readonly AppLogger _log;
    private readonly MonitorService _monitor;

    // Hidden form used purely as ISynchronizeInvoke for BeginInvoke
    private readonly Form _invokeHost;

    private StatusForm? _statusForm;

    public TrayApp(AppConfig cfg, AppLogger log, MonitorService monitor)
    {
        _cfg = cfg;
        _log = log;
        _monitor = monitor;

        // Hidden host form for cross-thread invoke
        _invokeHost = new Form
        {
            WindowState = FormWindowState.Minimized,
            ShowInTaskbar = false,
            Opacity = 0
        };
        _invokeHost.Show();
        _invokeHost.Hide();

        // ── Tray icon ─────────────────────────────────────────
        _trayIcon = new NotifyIcon
        {
            Text = "Baseplate Log Monitor",
            Visible = true,
            Icon = LoadIcon()
        };

        // Context menu
        var menu = new ContextMenuStrip();
        menu.Items.Add("📊 Open Status", null, OnOpenStatus);
        menu.Items.Add("📁 Open Log Folder", null, OnOpenLogFolder);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("❌ Exit", null, OnExit);

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += OnOpenStatus;

        // ── Subscribe to monitor events ───────────────────────
        _monitor.CycleCompleted += OnCycleCompleted;

        // ── Start monitoring ──────────────────────────────────
        _monitor.Start();
        _log.Info("TrayApp started.");
    }

    // ── Event handlers ────────────────────────────────────────

    private void OnCycleCompleted()
    {
        // Marshal back to UI thread via the hidden host form
        if (_invokeHost.IsHandleCreated)
        {
            _invokeHost.BeginInvoke(() =>
            {
                _trayIcon.Text = "Baseplate Log Monitor";
                _statusForm?.RefreshData(_monitor);
            });
        }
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
        _invokeHost.Dispose();
        Application.Exit();
    }

    // ── Icon ──────────────────────────────────────────────────

    private static Icon LoadIcon()
    {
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
