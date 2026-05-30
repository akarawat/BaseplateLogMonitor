using BaseplateLogMonitor.Models;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// Core monitoring loop.
/// - Scans for CSV files matching pattern within lookback window
/// - Parses each file
/// - Sends new rows to DB via DatabaseService
/// - Handles network outage by retrying next cycle
/// </summary>
public class MonitorService
{
    private readonly AppConfig       _cfg;
    private readonly AppLogger       _log;
    private readonly CsvParser       _parser;
    private readonly DatabaseService _db;

    private System.Threading.Timer? _timer;
    private bool _isRunning;
    private readonly object _cycleLock = new();

    // ── Stats (thread-safe reads for UI) ─────────────────────
    public DateTime? LastCycleAt      { get; private set; }
    public int       LastInserted     { get; private set; }
    public int       LastSkipped      { get; private set; }
    public string    LastCycleStatus  { get; private set; } = "Not started";
    public bool      DbConnected      => _db.IsConnected;
    public string    DbLastError      => _db.LastError;

    // ── Events for UI update ──────────────────────────────────
    public event Action? CycleCompleted;

    public MonitorService(AppConfig cfg, AppLogger log,
                          CsvParser parser, DatabaseService db)
    {
        _cfg    = cfg;
        _log    = log;
        _parser = parser;
        _db     = db;
    }

    // ── Start / Stop ──────────────────────────────────────────

    public void Start()
    {
        _log.Info($"MonitorService starting. Interval={_cfg.CheckIntervalMinutes}m, " +
                  $"Folder=[{_cfg.LogFolder}]");

        // Run immediately, then on interval
        var interval = TimeSpan.FromMinutes(_cfg.CheckIntervalMinutes);
        _timer = new System.Threading.Timer(
            _ => RunCycle(),
            null,
            TimeSpan.Zero,
            interval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        _log.Info("MonitorService stopped.");
    }

    // ── Main cycle ────────────────────────────────────────────

    private void RunCycle()
    {
        // Prevent overlapping cycles
        lock (_cycleLock)
        {
            if (_isRunning) return;
            _isRunning = true;
        }

        try
        {
            ExecuteCycle();
        }
        finally
        {
            lock (_cycleLock) _isRunning = false;
        }
    }

    private void ExecuteCycle()
    {
        LastCycleAt     = DateTime.Now;
        LastCycleStatus = "Running...";

        // 1. Check DB connectivity first
        if (!_db.TestConnection())
        {
            LastCycleStatus = $"DB offline — will retry next cycle";
            _log.Warn($"DB offline: {_db.LastError}");
            NotifyUI();
            return;
        }

        // 2. Discover files to process
        var files = DiscoverFiles();
        if (files.Count == 0)
        {
            LastCycleStatus = "No matching files found";
            _log.Info("Cycle: no matching files found.");
            NotifyUI();
            return;
        }

        _log.Info($"Cycle: found {files.Count} file(s) to process.");

        // 3. Parse + insert
        int totalInserted = 0, totalSkipped = 0;

        foreach (var file in files)
        {
            var entries = _parser.ParseFile(file);
            _log.Info($"  File [{Path.GetFileName(file)}]: {entries.Count} rows parsed.");

            if (entries.Count > 0)
            {
                var (ins, skip) = _db.InsertEntries(entries);
                totalInserted += ins;
                totalSkipped  += skip;
                _log.Info($"  → Inserted={ins}, Skipped(dup)={skip}");
            }
        }

        LastInserted    = totalInserted;
        LastSkipped     = totalSkipped;
        LastCycleStatus = $"OK — inserted {totalInserted}, skipped {totalSkipped}";

        NotifyUI();
    }

    // ── File discovery ────────────────────────────────────────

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
            var cutoffDate = DateTime.Today.AddDays(-_cfg.LookbackDays);

            var files = Directory
                .GetFiles(_cfg.LogFolder, _cfg.FilePattern,
                          SearchOption.TopDirectoryOnly)
                .Where(f => File.GetLastWriteTime(f).Date >= cutoffDate)
                .OrderBy(f => File.GetLastWriteTime(f))
                .ToList();

            return files;
        }
        catch (Exception ex)
        {
            _log.Error("DiscoverFiles failed", ex);
            return result;
        }
    }

    private void NotifyUI()
    {
        try { CycleCompleted?.Invoke(); }
        catch { }
    }
}
