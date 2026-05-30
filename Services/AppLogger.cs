namespace BaseplateLogMonitor.Services;

/// <summary>
/// Thread-safe file logger. Writes one log file per day.
/// Old files are cleaned up automatically based on retention setting.
/// </summary>
public sealed class AppLogger
{
    private readonly string _logFolder;
    private readonly int    _retentionDays;
    private readonly object _lock = new();

    public AppLogger(string logFolder, int retentionDays)
    {
        _logFolder     = logFolder;
        _retentionDays = retentionDays;
        Directory.CreateDirectory(_logFolder);
    }

    public void Info(string message)  => Write("INFO ", message);
    public void Warn(string message)  => Write("WARN ", message);
    public void Error(string message) => Write("ERROR", message);

    public void Error(string message, Exception ex)
        => Write("ERROR", $"{message} | {ex.GetType().Name}: {ex.Message}");

    // ── internal ──────────────────────────────────────────────

    private void Write(string level, string message)
    {
        try
        {
            string filePath = Path.Combine(
                _logFolder,
                $"AppLog_{DateTime.Now:yyyy-MM-dd}.txt");

            string line =
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";

            lock (_lock)
            {
                File.AppendAllText(filePath, line + Environment.NewLine,
                    System.Text.Encoding.UTF8);
            }

            // Best-effort cleanup (don't crash if it fails)
            TryCleanOldLogs();
        }
        catch { /* never throw from logger */ }
    }

    private DateTime _lastCleanup = DateTime.MinValue;

    private void TryCleanOldLogs()
    {
        // Only clean once per hour
        if ((DateTime.Now - _lastCleanup).TotalHours < 1) return;
        _lastCleanup = DateTime.Now;

        try
        {
            var cutoff = DateTime.Now.AddDays(-_retentionDays);
            foreach (var file in Directory.GetFiles(_logFolder, "AppLog_*.txt"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                    File.Delete(file);
            }
        }
        catch { }
    }
}
