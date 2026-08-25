using BaseplateLogMonitor.Models;
using System.Globalization;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// Parses machine-generated CSV log files (UTF-8).
///
/// Two file formats observed (auto-detected by delimiter):
///
/// FORMAT A — old (2024): COMMA-delimited, quoted headers
///   Header: Date,"	Time","	Cal. MP1", ...
///   Date  : M/d/yyyy  → 2/22/2024
///   Time  : h:mm:ss tt → 8:11:14 AM  (12-hour)
///
/// FORMAT B — new (2026): TAB-delimited, unquoted headers
///   Header: Date	 Time	 Cal. MP1 ...
///   Date  : dd-MMM-yy → 01-Aug-26
///   Time  : H:mm:ss   → 7:54:19   (24-hour, no AM/PM)
///
/// DiffMP1to4 can be negative in both formats.
/// </summary>
public class CsvParser
{
    private readonly AppLogger _log;
    private const int Cols = 9;

    public CsvParser(AppLogger log) => _log = log;

    // ── Public API ────────────────────────────────────────────

    public List<WeightLogEntry> ParseFile(string filePath, string prefix = "")
    {
        var results = new List<WeightLogEntry>();

        string fileName = Path.GetFileName(filePath);
        string sourceFile = string.IsNullOrWhiteSpace(prefix)
            ? fileName
            : $"{prefix}-{fileName}";

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open,
                                              FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, System.Text.Encoding.UTF8);

            string? headerLine = reader.ReadLine();
            if (headerLine is null) return results;

            // Auto-detect delimiter from header
            char delimiter = DetectDelimiter(headerLine);

            var rawLines = new List<string>();
            string? line;
            while ((line = reader.ReadLine()) is not null)
                rawLines.Add(line);

            if (rawLines.Count == 0) return results;

            var records = MergeRecords(rawLines, filePath, delimiter);

            foreach (var (cols, lineHint) in records)
            {
                var entry = ParseRecord(cols, lineHint, filePath, sourceFile);
                if (entry is not null) results.Add(entry);
            }

            _log.Info($"CsvParser: [{sourceFile}] delim=[{(delimiter == '\t' ? "TAB" : "COMMA")}] " +
                      $"→ {results.Count}/{records.Count} records parsed.");
        }
        catch (Exception ex)
        {
            _log.Error($"CsvParser: failed to read [{sourceFile}]", ex);
        }

        return results;
    }

    // ── Delimiter detection ───────────────────────────────────

    /// <summary>
    /// Count tabs vs commas in header to determine delimiter.
    /// Tab-delimited files will have far more tabs than commas.
    /// </summary>
    private static char DetectDelimiter(string header)
    {
        int tabs = header.Count(c => c == '\t');
        int commas = header.Count(c => c == ',');
        return tabs >= commas ? '\t' : ',';
    }

    // ── Multi-line record merge ───────────────────────────────

    private List<(List<string> Cols, int LineNo)> MergeRecords(
        List<string> rawLines, string filePath, char delimiter)
    {
        var results = new List<(List<string>, int)>();
        List<string>? buf = null;
        int bufLineNo = 0;

        void Flush()
        {
            if (buf is null) return;
            if (buf.Count >= Cols)
                results.Add((buf.Take(Cols).ToList(), bufLineNo));
            else
                _log.Warn($"CsvParser: line ~{bufLineNo} in [{Path.GetFileName(filePath)}]" +
                          $" — incomplete ({buf.Count} cols), skipped.");
            buf = null;
        }

        for (int i = 0; i < rawLines.Count; i++)
        {
            string raw = rawLines[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;

            var cols = SplitLine(raw, delimiter);
            if (cols.Count == 0) continue;

            bool hasDate = IsDateValue(cols[0]);

            if (hasDate)
            {
                Flush();
                buf = cols;
                bufLineNo = i + 2;
            }
            else
            {
                if (buf is null) continue;
                // Fill empty slots starting at position 6
                foreach (var v in cols)
                {
                    if (string.IsNullOrWhiteSpace(v)) continue;
                    for (int s = 6; s < Cols; s++)
                    {
                        if (s >= buf.Count) { buf.Add(v); break; }
                        if (string.IsNullOrWhiteSpace(buf[s])) { buf[s] = v; break; }
                    }
                }
            }

            // Flush if complete
            if (buf is not null && buf.Count >= Cols &&
                buf.Take(Cols).All(c => !string.IsNullOrWhiteSpace(c)))
                Flush();
        }

        Flush();
        return results;
    }

    // ── Record parsing ────────────────────────────────────────

    private WeightLogEntry? ParseRecord(List<string> cols, int lineNo,
                                        string filePath, string sourceFile)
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
                SourceFile = sourceFile
            };
        }
        catch (Exception ex)
        {
            _log.Warn($"CsvParser: line ~{lineNo} in [{Path.GetFileName(filePath)}] " +
                      $"parse error — {ex.Message} | data=[{string.Join("|", cols)}]");
            return null;
        }
    }

    // ── Line splitting ────────────────────────────────────────

    private static List<string> SplitLine(string line, char delimiter)
    {
        var result = new List<string>();

        if (delimiter == '\t')
        {
            // Tab: simple split, trim whitespace from each cell
            foreach (var part in line.Split('\t'))
                result.Add(part.Trim());
        }
        else
        {
            // Comma: handle quoted fields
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
        }

        return result;
    }

    // ── Date/Time parsing ─────────────────────────────────────

    private static bool IsDateValue(string s)
    {
        s = s.Trim();
        if (string.IsNullOrEmpty(s) || !char.IsDigit(s[0])) return false;
        // Has '/' (comma format) or '-' (tab format with month abbreviation)
        return s.Contains('/') || (s.Contains('-') && s.Length >= 9);
    }

    // Date formats (in priority order):
    //   dd-MMM-yy  → 01-Aug-26   (new TAB format)
    //   dd-MMM-yyyy→ 01-Aug-2026
    //   M/d/yyyy   → 2/22/2024   (old COMMA format)
    //   dd/MM/yyyy → 21/02/2024
    //   dd-MM-yyyy → 21-02-2024
    private static readonly string[] DateFormats =
    {
        "dd-MMM-yy",
        "dd-MMM-yyyy",
        "M/d/yyyy",
        "dd/MM/yyyy",
        "d/MM/yyyy",
        "dd-MM-yyyy",
        "d-MM-yyyy",
        "M-d-yyyy",
        "yyyy-MM-dd"
    };

    private static DateOnly ParseDate(string raw)
    {
        raw = raw.Trim();
        foreach (var fmt in DateFormats)
            if (DateOnly.TryParseExact(raw, fmt,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d;
        return DateOnly.FromDateTime(
            DateTime.Parse(raw, CultureInfo.InvariantCulture));
    }

    // Time formats:
    //   H:mm:ss    → 7:54:19   (24-hour, new TAB format)
    //   HH:mm:ss   → 07:54:19
    //   h:mm:ss tt → 8:11:14 AM (12-hour, old COMMA format)
    //   hh:mm:ss tt→ 08:11:14 AM
    private static readonly string[] TimeFormats =
    {
        "H:mm:ss",
        "HH:mm:ss",
        "h:mm:ss tt",
        "hh:mm:ss tt"
    };

    private static TimeOnly ParseTime(string raw)
    {
        raw = raw.Trim();
        foreach (var fmt in TimeFormats)
            if (TimeOnly.TryParseExact(raw, fmt,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                return t;
        return TimeOnly.FromDateTime(
            DateTime.Parse(raw, CultureInfo.InvariantCulture));
    }
}
