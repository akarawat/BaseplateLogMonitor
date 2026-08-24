using BaseplateLogMonitor.Models;
using System.Globalization;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// Parses machine-generated CSV log files (UTF-8, comma-delimited).
///
/// Real-world file quirks handled:
///   1. Header columns have leading \t characters → stripped automatically
///   2. Date format : M/d/yyyy  (e.g. 1/5/2026, 1/17/2025)
///   3. Time format : h:mm:ss tt  (e.g. 8:11:14 AM, 10:24:17 AM)
///   4. DiffMP1to4  : can be negative (e.g. -64, -18)
///   5. SPLIT ROWS  : a single logical record may be spread across 2–5 raw
///                    lines when the machine writes a line break inside a field.
///                    Two patterns observed:
///
///      Pattern A — tail split (continuation has no date):
///        "1/16/2025","8:30:52 AM","27201","26776","695","790 61782657"  ← 6 cols
///        "","8","1827","1836"                                            ← 4 cols, col[0]=""
///
///      Pattern B — repeated SeriesNo lines (corrupted):
///        "1/15/2025","11:01:12 AM","27201","26776","dul","790 61782639" ← 6 cols
///        "790 61782639"                                                  ← 1 col
///        "790 61782639"                                                  ← 1 col
///        "790 61782639"                                                  ← 1 col
///        "790 61782639","-45","1826","1782"                              ← 4 cols
///
///   Rows that cannot be reconstructed into 9 valid columns are logged and skipped.
/// </summary>
public class CsvParser
{
    private readonly AppLogger _log;
    private const int Cols = 9;

    public CsvParser(AppLogger log) => _log = log;

    // ── Public API ────────────────────────────────────────────

    public List<WeightLogEntry> ParseFile(string filePath)
    {
        var results = new List<WeightLogEntry>();
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open,
                                              FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, System.Text.Encoding.UTF8);

            // Skip header
            string? header = reader.ReadLine();
            if (header is null) return results;

            // Read all remaining lines into a list for multi-line merging
            var rawLines = new List<string>();
            string? line;
            while ((line = reader.ReadLine()) is not null)
                rawLines.Add(line);

            var records = MergeRecords(rawLines, filePath);

            foreach (var (cols, lineHint) in records)
            {
                var entry = ParseRecord(cols, lineHint, filePath);
                if (entry is not null) results.Add(entry);
            }

            _log.Info($"CsvParser: [{Path.GetFileName(filePath)}] → " +
                      $"{results.Count}/{records.Count} records parsed.");
        }
        catch (Exception ex)
        {
            _log.Error($"CsvParser: failed to read [{filePath}]", ex);
        }
        return results;
    }

    // ── Multi-line merge ──────────────────────────────────────

    /// <summary>
    /// Accumulates raw CSV lines into logical records (each with 9 columns).
    /// Returns list of (columns[], lineNumber) tuples.
    /// </summary>
    private List<(List<string> Cols, int LineNo)> MergeRecords(
        List<string> rawLines, string filePath)
    {
        var results = new List<(List<string>, int)>();

        List<string>? buf = null;   // current record being built
        int bufLineNo = 0;

        void Flush()
        {
            if (buf is null) return;
            // Validate: must have 9 columns filled
            if (buf.Count >= Cols)
                results.Add((buf.Take(Cols).ToList(), bufLineNo));
            else
                _log.Warn($"CsvParser: line ~{bufLineNo} in " +
                          $"[{Path.GetFileName(filePath)}] — incomplete record " +
                          $"({buf.Count} cols), skipped.");
            buf = null;
        }

        for (int i = 0; i < rawLines.Count; i++)
        {
            string raw = rawLines[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;

            var cols = SplitCsv(raw);
            if (cols.Count == 0) continue;

            bool hasDate = IsDateValue(cols[0]);

            if (hasDate)
            {
                Flush();           // commit previous record
                buf = cols;
                bufLineNo = i + 2; // +1 for header, +1 for 1-based
            }
            else
            {
                if (buf is null) continue; // orphan continuation line

                // Fill empty slots in buf starting from position 6
                foreach (var v in cols)
                {
                    if (string.IsNullOrWhiteSpace(v)) continue;
                    // Find first empty slot in buf at index >= 6
                    bool placed = false;
                    for (int s = 6; s < Cols; s++)
                    {
                        if (s >= buf.Count)
                        {
                            buf.Add(v);
                            placed = true;
                            break;
                        }
                        if (string.IsNullOrWhiteSpace(buf[s]))
                        {
                            buf[s] = v;
                            placed = true;
                            break;
                        }
                    }
                    // If all slots 6-8 already filled → record is complete; ignore extra
                }
            }

            // If buffer is now complete, flush immediately
            if (buf is not null && buf.Count >= Cols &&
                buf.Take(Cols).All(c => !string.IsNullOrWhiteSpace(c)))
            {
                Flush();
            }
        }

        Flush(); // last record
        return results;
    }

    // ── Record → WeightLogEntry ───────────────────────────────

    private WeightLogEntry? ParseRecord(List<string> cols, int lineNo, string filePath)
    {
        try
        {
            return new WeightLogEntry
            {
                LogDate = ParseDate(cols[0]),
                LogTime = ParseTime(cols[1]),
                CalMP1 = int.Parse(cols[2], CultureInfo.InvariantCulture),
                CalMP4 = int.Parse(cols[3], CultureInfo.InvariantCulture),
                UserCode = cols[4],
                SeriesNo = cols[5],
                DiffMP1to4 = decimal.Parse(cols[6], CultureInfo.InvariantCulture),
                MP1 = decimal.Parse(cols[7], CultureInfo.InvariantCulture),
                MP4 = decimal.Parse(cols[8], CultureInfo.InvariantCulture),
                SourceFile = Path.GetFileName(filePath)
            };
        }
        catch (Exception ex)
        {
            _log.Warn($"CsvParser: line ~{lineNo} in [{Path.GetFileName(filePath)}] " +
                      $"parse error — {ex.Message} | data=[{string.Join("|", cols)}]");
            return null;
        }
    }

    // ── CSV split (handles comma inside quotes) ───────────────

    private static List<string> SplitCsv(string line)
    {
        var result = new List<string>();
        bool inQuote = false;
        var current = new System.Text.StringBuilder();

        foreach (char c in line)
        {
            if (c == '"') { inQuote = !inQuote; }
            else if (c == ',' && !inQuote)
            {
                result.Add(current.ToString().Trim().TrimStart('\t'));
                current.Clear();
            }
            else { current.Append(c); }
        }
        result.Add(current.ToString().Trim().TrimStart('\t'));
        return result;
    }

    // ── Helpers ───────────────────────────────────────────────

    private static bool IsDateValue(string s)
    {
        // Matches M/d/yyyy or similar date patterns
        s = s.Trim();
        return s.Length >= 6 && s.Contains('/') &&
               char.IsDigit(s[0]);
    }

    // Date: M/d/yyyy (e.g. 1/5/2026) with fallbacks
    private static readonly string[] DateFormats =
        { "M/d/yyyy", "d-MM-yyyy", "dd-MM-yyyy", "M-d-yyyy", "yyyy-MM-dd" };

    private static DateOnly ParseDate(string raw)
    {
        raw = raw.Trim();
        foreach (var fmt in DateFormats)
            if (DateOnly.TryParseExact(raw, fmt, CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, out var d))
                return d;
        return DateOnly.FromDateTime(
            DateTime.Parse(raw, CultureInfo.InvariantCulture));
    }

    // Time: h:mm:ss tt (e.g. 8:11:14 AM) with fallbacks
    private static readonly string[] TimeFormats =
        { "h:mm:ss tt", "hh:mm:ss tt", "H:mm:ss", "HH:mm:ss" };

    private static TimeOnly ParseTime(string raw)
    {
        raw = raw.Trim();
        foreach (var fmt in TimeFormats)
            if (TimeOnly.TryParseExact(raw, fmt, CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, out var t))
                return t;
        return TimeOnly.FromDateTime(
            DateTime.Parse(raw, CultureInfo.InvariantCulture));
    }
}
