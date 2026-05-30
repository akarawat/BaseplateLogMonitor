using BaseplateLogMonitor.Models;
using BaseplateLogMonitor.Services;
using BaseplateLogMonitor.UI;

namespace BaseplateLogMonitor;

/// <summary>
/// Entry point for the Baseplate Log Monitor system tray application.
/// </summary>
internal static class Program
{
    [STAThread]
    static void Main()
    {
        // Prevent duplicate instances
        using var mutex = new System.Threading.Mutex(
            true, "BaseplateLogMonitor_SingleInstance", out bool isNew);

        if (!isNew)
        {
            MessageBox.Show(
                "Baseplate Log Monitor is already running.\n\nCheck the notification area (system tray).",
                "Already Running",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.SystemAware);

        // ── Bootstrap ─────────────────────────────────────────
        var cfg  = AppConfig.Load();
        var log  = new AppLogger(cfg.AppLogFolder, cfg.LogRetentionDays);

        log.Info("=== Baseplate Log Monitor starting ===");
        log.Info($"Config: Server={cfg.Server}, DB={cfg.Database}, " +
                 $"Folder=[{cfg.LogFolder}], Interval={cfg.CheckIntervalMinutes}m");

        // Register Windows startup shortcut (silently, once)
        try { StartupHelper.Register(); }
        catch (Exception ex) { log.Warn($"Startup registration failed: {ex.Message}"); }

        // Compose services
        var parser  = new CsvParser(log);
        var db      = new DatabaseService(cfg, log);
        var monitor = new MonitorService(cfg, log, parser, db);

        // ── Run as System Tray app (no main window) ───────────
        Application.Run(new TrayApp(cfg, log, monitor));

        log.Info("=== Baseplate Log Monitor stopped ===");
    }
}
