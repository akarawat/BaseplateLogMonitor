using BaseplateLogMonitor.Models;
using System.Globalization;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// Parses the machine-generated CSV log files (UTF-8).
///
/// Actual file format discovered from real file inspection:
///   - Delimiter : COMMA (,)
///   - Header    : column names have leading \t characters (e.g. "\tTime")
///                 → strip whitespace/tabs from all column names
///   - Date fmt  : M/d/yyyy  (e.g. 1/5/2026, 12/31/2026)
///   - Time fmt  : h:mm:ss tt  (e.g. 8:11:14 AM, 10:24:17 AM)
///   - DiffMP1to4: can be negative
///   - Line ending: \r\n (Windows)
///
/// Column order (0-based):
///   0=Date  1=Time  2=Cal.MP1  3=Cal.MP4  4=User  5=SeriesNo
///   6=DiffMP1to4  7=MP1  8=MP4
/// </summary>
public class CsvParser
{
    private readonly AppLogger _log;

    // Expected column count (after splitting by comma)
    private const int ExpectedColumns = 9;

    public CsvParser(AppLogger log)
    {
        _log = log;
    }

    /// <summary>
    /// Parse all data rows from a single log file.
    /// Returns an empty list if the file cannot be read or has no valid rows.
    /// </summary>
    public List<WeightLogEntry> ParseFile(string filePath)
    {
        var results = new List<WeightLogEntry>();

        try
        {
            // Open with FileShare.ReadWrite so we can read while machine writes
            using var fs     = new FileStream(filePath, FileMode.Open,
                                              FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, System.Text.Encoding.UTF8);

            // Read and validate header row
            string? headerLine = reader.ReadLine();
            if (headerLine is null)
            {
                _log.Warn($"CsvParser: [{Path.GetFileName(filePath)}] is empty.");
                return results;
            }

            // Validate header contains expected columns (case-insensitive, trim tabs/spaces)
            var headers = headerLine.Split(',')
                                    .Select(h => h.Trim().TrimStart('\t'))
                                    .ToArray();

            if (!ValidateHeader(headers, filePath))
                return results;

            int lineNo = 1;
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                lineNo++;
                if (string.IsNullOrWhiteSpace(line)) continue;

                var entry = ParseLine(line, filePath, lineNo);
                if (entry is not null)
                    results.Add(entry);
            }

            _log.Info($"CsvParser: [{Path.GetFileName(filePath)}] → {results.Count} rows parsed.");
        }
        catch (Exception ex)
        {
            _log.Error($"CsvParser: failed to read [{filePath}]", ex);
        }

        return results;
    }

    // ── private ───────────────────────────────────────────────

    private bool ValidateHeader(string[] headers, string filePath)
    {
        if (headers.Length < ExpectedColumns)
        {
            _log.Warn($"CsvParser: [{Path.GetFileName(filePath)}] header has only " +
                      $"{headers.Length} columns (expected {ExpectedColumns}) — skipped.");
            return false;
        }
        return true;
    }

    private WeightLogEntry? ParseLine(string line, string filePath, int lineNo)
    {
        var cols = line.Split(',');
        if (cols.Length < ExpectedColumns)
        {
            _log.Warn($"CsvParser: line {lineNo} in [{Path.GetFileName(filePath)}] " +
                      $"has only {cols.Length} columns — skipped.");
            return null;
        }

        try
        {
            return new WeightLogEntry
            {
                LogDate    = ParseDate(cols[0].Trim()),
                LogTime    = ParseTime(cols[1].Trim()),
                CalMP1     = int.Parse(cols[2].Trim(), CultureInfo.InvariantCulture),
                CalMP4     = int.Parse(cols[3].Trim(), CultureInfo.InvariantCulture),
                UserCode   = cols[4].Trim(),
                SeriesNo   = cols[5].Trim(),
                DiffMP1to4 = decimal.Parse(cols[6].Trim(), CultureInfo.InvariantCulture),
                MP1        = decimal.Parse(cols[7].Trim(), CultureInfo.InvariantCulture),
                MP4        = decimal.Parse(cols[8].Trim(), CultureInfo.InvariantCulture),
                SourceFile = Path.GetFileName(filePath)
            };
        }
        catch (Exception ex)
        {
            _log.Warn($"CsvParser: line {lineNo} in [{Path.GetFileName(filePath)}] " +
                      $"parse error — {ex.Message} | raw=[{line}]");
            return null;
        }
    }

    // ── Date parsing ──────────────────────────────────────────
    // Format: M/d/yyyy  (e.g. 1/5/2026, 12/31/2026)

    private static readonly string[] DateFormats =
    {
        "M/d/yyyy",    // 1/5/2026   ← actual format from file
        "d-MM-yyyy",   // 02-06-2026 ← format shown in spec (fallback)
        "dd-MM-yyyy",
        "M-d-yyyy",
        "yyyy-MM-dd"
    };

    private static DateOnly ParseDate(string raw)
    {
        foreach (var fmt in DateFormats)
        {
            if (DateOnly.TryParseExact(raw, fmt,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d;
        }
        // Last resort: let framework infer
        return DateOnly.FromDateTime(DateTime.Parse(raw, CultureInfo.InvariantCulture));
    }

    // ── Time parsing ──────────────────────────────────────────
    // Format: h:mm:ss tt  (e.g. 8:11:14 AM, 10:24:17 AM)

    private static readonly string[] TimeFormats =
    {
        "h:mm:ss tt",   // 8:11:14 AM  ← actual format from file
        "hh:mm:ss tt",  // 08:11:14 AM
        "H:mm:ss",      // 8:11:14 (24h)
        "HH:mm:ss"      // 08:11:14 (24h)
    };

    private static TimeOnly ParseTime(string raw)
    {
        foreach (var fmt in TimeFormats)
        {
            if (TimeOnly.TryParseExact(raw, fmt,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                return t;
        }
        return TimeOnly.FromDateTime(DateTime.Parse(raw, CultureInfo.InvariantCulture));
    }
}
