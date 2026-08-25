using BaseplateLogMonitor.Models;
using System.Globalization;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// Core monitoring loop.
/// Scans ALL csv files in the folder, ordered by date parsed from filename.
/// SP handles duplicate detection — safe to re-scan on every cycle.
///
/// Filename date formats supported (in priority order):
///   dd-MMM-yy   → 01-Apr-24   (most common — machine default)
///   dd-MMM-yyyy → 01-Apr-2024
///   dd-MM-yyyy  → 21-02-2024
///   M-dd-yyyy   → 2-22-2024   (US format, rare)
///   M-d-yyyy    → 1-5-2026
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

    public DateTime? LastCycleAt { get; private set; }
    public int LastInserted { get; private set; }
    public int LastSkipped { get; private set; }
    public string LastCycleStatus { get; private set; } = "Not started";
    public bool DbConnected => _db.IsConnected;
    public string DbLastError => _db.LastError;

    public event Action? CycleCompleted;

    // Filename date formats tried in priority order.
    // IMPORTANT: month-name formats (MMM) MUST come before numeric (MM)
    // so "01-Apr-24" is not misinterpreted as dd-MM-yy.
    private static readonly string[] FilenameDateFormats =
    {
        "dd-MMM-yy",    // 01-Apr-24   ← most files
        "dd-MMM-yyyy",  // 01-Apr-2024
        "dd-MM-yyyy",   // 21-02-2024
        "dd-MM-yy",     // 21-02-24
        "M-dd-yyyy",    // 2-22-2024
        "M-d-yyyy",     // 1-5-2026
        "d-M-yyyy",     // 5-1-2026
    };

    public MonitorService(AppConfig cfg, AppLogger log,
                          CsvParser parser, DatabaseService db)
    {
        _cfg = cfg;
        _log = log;
        _parser = parser;
        _db = db;
    }

    public void Start()
    {
        _log.Info($"MonitorService starting. Prefix=[{_cfg.Prefix}], " +
                  $"Interval={_cfg.CheckIntervalMinutes}m, Folder=[{_cfg.LogFolder}]");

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
            var entries = _parser.ParseFile(file, _cfg.Prefix);
            if (entries.Count > 0)
            {
                var (ins, skip) = _db.InsertEntries(entries);
                totalInserted += ins;
                totalSkipped += skip;
                if (ins > 0)
                    _log.Info($"  [{_cfg.Prefix}-{Path.GetFileName(file)}] " +
                              $"Inserted={ins}, Skipped={skip}");
            }
        }

        LastInserted = totalInserted;
        LastSkipped = totalSkipped;
        LastCycleStatus = $"OK — inserted {totalInserted}, skipped {totalSkipped}";

        NotifyUI();
    }

    // ── File discovery — ALL files, sorted oldest → newest ────

    private List<string> DiscoverFiles()
    {
        if (!Directory.Exists(_cfg.LogFolder))
        {
            _log.Warn($"Log folder not found: [{_cfg.LogFolder}]");
            return new List<string>();
        }

        try
        {
            var files = Directory
                .GetFiles(_cfg.LogFolder, _cfg.FilePattern, SearchOption.TopDirectoryOnly)
                .Select(f => (Path: f, Date: GetFileDate(f)))
                .OrderBy(x => x.Date)
                .Select(x => x.Path)
                .ToList();

            _log.Info($"DiscoverFiles: {files.Count} file(s) in [{_cfg.LogFolder}].");
            return files;
        }
        catch (Exception ex)
        {
            _log.Error("DiscoverFiles failed", ex);
            return new List<string>();
        }
    }

    // ── Parse date from filename ──────────────────────────────

    private DateTime GetFileDate(string filePath)
    {
        // Take first token before space (e.g. "01-Apr-24" from "01-Apr-24 Foot adjustingB4-B5xx.csv")
        string token = Path.GetFileNameWithoutExtension(filePath)
                           .Split(' ')[0];

        foreach (var fmt in FilenameDateFormats)
        {
            if (DateTime.TryParseExact(token, fmt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var dt))
                return dt;
        }

        // Cannot parse date from name → use LastWriteTime as fallback
        _log.Warn($"GetFileDate: unrecognised date format in [{Path.GetFileName(filePath)}] " +
                  $"(token=[{token}]) — using LastWriteTime.");
        return File.GetLastWriteTime(filePath);
    }

    private void NotifyUI()
    {
        try { CycleCompleted?.Invoke(); }
        catch { }
    }
}
