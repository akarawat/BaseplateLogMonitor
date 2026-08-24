using System.Text.RegularExpressions;

namespace BaseplateLogMonitor.Models;

/// <summary>
/// Reads and holds all settings from config.ini.
/// Built-in INI parser — no external NuGet dependency.
///
/// Supported syntax:
///   [Section]
///   Key=Value
///   ; comment line
///   # comment line
/// </summary>
public class AppConfig
{
    // ── Database ──────────────────────────────────────────────
    public string Server { get; private set; } = "btdb04";
    public int Port { get; private set; } = 1433;
    public string Database { get; private set; } = "BTBIDataUtilize";
    public string User { get; private set; } = "usrbtbidatautil";
    public string Password { get; private set; } = "0)U!iTo#i9Qx";
    public int ConnectionTimeout { get; private set; } = 30;
    public int CommandTimeout { get; private set; } = 60;

    // ── Monitor ───────────────────────────────────────────────
    public string LogFolder { get; private set; } = @"C:\Bernina International AG\Foot adjusting device GSV3\measured data";
    public int CheckIntervalMinutes { get; private set; } = 5;
    public string FilePattern { get; private set; } = "*.csv";
    public int LookbackDays { get; private set; } = 1;

    // ── Application Logging ───────────────────────────────────
    public string AppLogFolder { get; private set; } = @"C:\Baseplate\AppLogs";
    public int LogRetentionDays { get; private set; } = 30;

    // ── Derived ───────────────────────────────────────────────
    public string ConnectionString =>
        $"Server={Server};Database={Database};User Id={User};Password={Password};" +
        $"Trusted_Connection=False;MultipleActiveResultSets=true;" +
        $"Connect Timeout={ConnectionTimeout};TrustServerCertificate=True;";

    // ─────────────────────────────────────────────────────────

    private static readonly string ConfigPath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini");

    public static AppConfig Load()
    {
        var cfg = new AppConfig();
        if (!File.Exists(ConfigPath))
            return cfg;

        var ini = IniReader.Read(ConfigPath);

        // Database
        cfg.Server = ini.Get("Database", "Server", cfg.Server);
        cfg.Port = ini.GetInt("Database", "Port", cfg.Port);
        cfg.Database = ini.Get("Database", "Database", cfg.Database);
        cfg.User = ini.Get("Database", "User", cfg.User);
        cfg.Password = ini.Get("Database", "Password", cfg.Password);
        cfg.ConnectionTimeout = ini.GetInt("Database", "ConnectionTimeoutSec", cfg.ConnectionTimeout);
        cfg.CommandTimeout = ini.GetInt("Database", "CommandTimeoutSec", cfg.CommandTimeout);

        // Monitor
        cfg.LogFolder = ini.Get("Monitor", "LogFolder", cfg.LogFolder);
        cfg.CheckIntervalMinutes = ini.GetInt("Monitor", "CheckIntervalMinutes", cfg.CheckIntervalMinutes);
        cfg.FilePattern = ini.Get("Monitor", "FilePattern", cfg.FilePattern);
        cfg.LookbackDays = ini.GetInt("Monitor", "LookbackDays", cfg.LookbackDays);

        // Logging
        cfg.AppLogFolder = ini.Get("Logging", "AppLogFolder", cfg.AppLogFolder);
        cfg.LogRetentionDays = ini.GetInt("Logging", "LogRetentionDays", cfg.LogRetentionDays);

        // Clamp minimum interval
        if (cfg.CheckIntervalMinutes < 1) cfg.CheckIntervalMinutes = 1;

        return cfg;
    }
}

// ── Minimal INI reader (no external dependency) ───────────────

internal sealed class IniReader
{
    // dict[section][key] = value
    private readonly Dictionary<string, Dictionary<string, string>> _data
        = new(StringComparer.OrdinalIgnoreCase);

    public static IniReader Read(string path)
    {
        var reader = new IniReader();
        string currentSection = "";

        foreach (var rawLine in File.ReadAllLines(path, System.Text.Encoding.UTF8))
        {
            // Strip inline comments and trim
            string line = StripComment(rawLine).Trim();
            if (string.IsNullOrEmpty(line)) continue;

            // Section header
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line[1..^1].Trim();
                if (!reader._data.ContainsKey(currentSection))
                    reader._data[currentSection] = new Dictionary<string, string>(
                        StringComparer.OrdinalIgnoreCase);
                continue;
            }

            // Key=Value
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;

            string key = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();

            if (!reader._data.ContainsKey(currentSection))
                reader._data[currentSection] = new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);

            reader._data[currentSection][key] = value;
        }

        return reader;
    }

    public string Get(string section, string key, string fallback)
    {
        if (_data.TryGetValue(section, out var sec) &&
            sec.TryGetValue(key, out var val) &&
            !string.IsNullOrWhiteSpace(val))
            return val;
        return fallback;
    }

    public int GetInt(string section, string key, int fallback)
    {
        var s = Get(section, key, "");
        return int.TryParse(s, out int v) ? v : fallback;
    }

    // Strip ; or # comments that are NOT inside a value
    private static string StripComment(string line)
    {
        // Only strip if ; or # appears before any '=' (i.e. it's a comment line)
        // For values after '=', preserve them as-is (passwords may contain ; or #)
        int eq = line.IndexOf('=');
        if (eq < 0)
        {
            // No '=' → could be section or comment line — strip from first ; or #
            int c = IndexOfCommentChar(line, 0);
            return c >= 0 ? line[..c] : line;
        }
        // Has '=' → strip comments only in the key part (before '=')
        int keyComment = IndexOfCommentChar(line, 0);
        if (keyComment >= 0 && keyComment < eq)
            return line[..keyComment];

        return line;
    }

    private static int IndexOfCommentChar(string s, int start)
    {
        for (int i = start; i < s.Length; i++)
            if (s[i] == ';' || s[i] == '#') return i;
        return -1;
    }
}
