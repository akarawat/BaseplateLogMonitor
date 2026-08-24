using BaseplateLogMonitor.Models;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// Core monitoring loop.
///
/// File discovery strategy:
///   - Scan ALL csv files in the folder (no date cutoff)
///   - SP handles duplicate detection — already-inserted rows are skipped
///   - This means if network was down for days, all pending files are
///     caught up automatically on reconnection
///   - LookbackDays in config.ini is no longer used for filtering,
///     but kept for future reference
/// </summary>
public class MonitorService
{
    private readonly AppConfig _cfg;
    private readonly AppLogger _log;
    private readonly CsvParser _parser;
    private readonly DatabaseService _db;

    private System.Threading.Timer? _timer;
    private bool _isRunning;
    private readonly object _cycleLock = new();

    // ── Stats for UI ──────────────────────────────────────────
    public DateTime? LastCycleAt { get; private set; }
    public int LastInserted { get; private set; }
    public int LastSkipped { get; private set; }
    public string LastCycleStatus { get; private set; } = "Not started";
    public bool DbConnected => _db.IsConnected;
    public string DbLastError => _db.LastError;

    public event Action? CycleCompleted;

    public MonitorService(AppConfig cfg, AppLogger log,
                          CsvParser parser, DatabaseService db)
    {
        _cfg = cfg;
        _log = log;
        _parser = parser;
        _db = db;
    }

    // ── Start / Stop ──────────────────────────────────────────

    public void Start()
    {
        _log.Info($"MonitorService starting. Interval={_cfg.CheckIntervalMinutes}m, " +
                  $"Folder=[{_cfg.LogFolder}]");

        var interval = TimeSpan.FromMinutes(_cfg.CheckIntervalMinutes);
        _timer = new System.Threading.Timer(_ => RunCycle(), null,
                                            TimeSpan.Zero, interval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        _log.Info("MonitorService stopped.");
    }

    // ── Cycle ─────────────────────────────────────────────────

    private void RunCycle()
    {
        lock (_cycleLock)
        {
            if (_isRunning) return;
            _isRunning = true;
        }
        try { ExecuteCycle(); }
        finally { lock (_cycleLock) _isRunning = false; }
    }

    private void ExecuteCycle()
    {
        LastCycleAt = DateTime.Now;
        LastCycleStatus = "Running...";

        if (!_db.TestConnection())
        {
            LastCycleStatus = "DB offline — will retry next cycle";
            _log.Warn($"DB offline: {_db.LastError}");
            NotifyUI();
            return;
        }

        var files = DiscoverFiles();
        if (files.Count == 0)
        {
            LastCycleStatus = "No matching files found";
            _log.Info($"Cycle: no files found in [{_cfg.LogFolder}].");
            NotifyUI();
            return;
        }

        _log.Info($"Cycle: {files.Count} file(s) found.");

        int totalInserted = 0, totalSkipped = 0;
        foreach (var file in files)
        {
            var entries = _parser.ParseFile(file);
            _log.Info($"  [{Path.GetFileName(file)}] → {entries.Count} records parsed.");

            if (entries.Count > 0)
            {
                var (ins, skip) = _db.InsertEntries(entries);
                totalInserted += ins;
                totalSkipped += skip;
                _log.Info($"  → Inserted={ins}, Skipped(dup)={skip}");
            }
        }

        LastInserted = totalInserted;
        LastSkipped = totalSkipped;
        LastCycleStatus = $"OK — inserted {totalInserted}, skipped {totalSkipped}";

        NotifyUI();
    }

    // ── File discovery — scan ALL files, oldest first ─────────

    private List<string> DiscoverFiles()
    {
        var result = new List<string>();

        if (!Directory.Exists(_cfg.LogFolder))
        {
            _log.Warn($"Log folder not found: [{_cfg.LogFolder}]");
            return result;
        }

        try
        {
            // Sort by date parsed from filename so older files are processed first
            // SP deduplicates — no risk of double-insert
            result = Directory
                .GetFiles(_cfg.LogFolder, _cfg.FilePattern, SearchOption.TopDirectoryOnly)
                .OrderBy(GetFileDate)
                .ToList();

            _log.Info($"DiscoverFiles: {result.Count} file(s) in [{_cfg.LogFolder}].");
        }
        catch (Exception ex)
        {
            _log.Error("DiscoverFiles failed", ex);
        }

        return result;
    }

    // ── Parse date from filename for sort order ───────────────
    // e.g. "1-17-2025 Foot adjustingB7xx.csv" → 2025-01-17
    // Falls back to LastWriteTime if no date found in name.

    private static readonly string[] FilenameDateFormats =
        { "M-d-yyyy", "d-MM-yyyy", "dd-MM-yyyy", "M-d-yy" };

    private static DateTime GetFileDate(string filePath)
    {
        string token = Path.GetFileNameWithoutExtension(filePath).Split(' ', '_')[0];
        foreach (var fmt in FilenameDateFormats)
            if (DateTime.TryParseExact(token, fmt,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var dt))
                return dt;
        return File.GetLastWriteTime(filePath);
    }

    private void NotifyUI()
    {
        try { CycleCompleted?.Invoke(); }
        catch { }
    }
}
