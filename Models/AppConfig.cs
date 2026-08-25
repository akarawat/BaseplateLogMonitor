using System.Reflection;
using System.Text.Json;

namespace BaseplateLogMonitor.Models;

/// <summary>
/// Loads configuration from two sources:
///
///   appsettings.json  — embedded in exe (Database settings, invisible to end users)
///   config.ini        — beside the exe   (Monitor + Logging, editable at site)
/// </summary>
public class AppConfig
{
    // ── Database (from appsettings.json embedded) ─────────────
    public string Server { get; private set; } = "btdb04";
    public string Database { get; private set; } = "BTBIDataUtilize";
    public string User { get; private set; } = "usrhookparing";
    public string Password { get; private set; } = "";
    public int ConnectionTimeout { get; private set; } = 30;
    public int CommandTimeout { get; private set; } = 60;

    // ── Monitor (from config.ini) ─────────────────────────────
    public string Prefix { get; private set; } = "";
    public string LogFolder { get; private set; } = "";
    public int CheckIntervalMinutes { get; private set; } = 5;
    public string FilePattern { get; private set; } = "*.csv";

    // ── Logging (from config.ini) ─────────────────────────────
    public string AppLogFolder { get; private set; } = @"C:\Baseplate\AppLogs";
    public int LogRetentionDays { get; private set; } = 30;

    // ── Derived ───────────────────────────────────────────────
    public string ConnectionString =>
        $"Server={Server};Database={Database};User Id={User};Password={Password};" +
        $"Trusted_Connection=False;MultipleActiveResultSets=true;" +
        $"Connect Timeout={ConnectionTimeout};TrustServerCertificate=True;";

    // ─────────────────────────────────────────────────────────

    private static readonly string ConfigIniPath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini");

    public static AppConfig Load()
    {
        var cfg = new AppConfig();
        cfg.LoadFromEmbeddedJson();   // DB settings
        cfg.LoadFromIni();            // Monitor + Logging settings
        return cfg;
    }

    // ── Load DB settings from embedded appsettings.json ───────

    private void LoadFromEmbeddedJson()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            // Resource name: {AssemblyName}.{filename}
            string resName = "BaseplateLogMonitor.appsettings.json";

            using var stream = assembly.GetManifestResourceStream(resName);
            if (stream is null) return;

            using var doc = JsonDocument.Parse(stream);
            var db = doc.RootElement.GetProperty("Database");

            Server = GetStr(db, "Server", Server);
            Database = GetStr(db, "Database", Database);
            User = GetStr(db, "User", User);
            Password = GetStr(db, "Password", Password);
            ConnectionTimeout = GetInt(db, "ConnectionTimeoutSec", ConnectionTimeout);
            CommandTimeout = GetInt(db, "CommandTimeoutSec", CommandTimeout);
        }
        catch (Exception ex)
        {
            // Will surface in app log after logger is initialised
            System.Diagnostics.Debug.WriteLine($"appsettings.json load error: {ex.Message}");
        }
    }

    // ── Load Monitor + Logging settings from config.ini ───────

    private void LoadFromIni()
    {
        if (!File.Exists(ConfigIniPath)) return;

        var ini = IniReader.Read(ConfigIniPath);

        // Monitor
        Prefix = ini.Get("Monitor", "Prefix", Prefix);
        LogFolder = ini.Get("Monitor", "LogFolder", LogFolder);
        CheckIntervalMinutes = ini.GetInt("Monitor", "CheckIntervalMinutes", CheckIntervalMinutes);
        FilePattern = ini.Get("Monitor", "FilePattern", FilePattern);

        // Logging
        AppLogFolder = ini.Get("Logging", "AppLogFolder", AppLogFolder);
        LogRetentionDays = ini.GetInt("Logging", "LogRetentionDays", LogRetentionDays);

        if (CheckIntervalMinutes < 1) CheckIntervalMinutes = 1;
    }

    // ── JSON helpers ──────────────────────────────────────────

    private static string GetStr(JsonElement el, string key, string fallback)
    {
        if (el.TryGetProperty(key, out var v) &&
            v.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(v.GetString()))
            return v.GetString()!;
        return fallback;
    }

    private static int GetInt(JsonElement el, string key, int fallback)
    {
        if (el.TryGetProperty(key, out var v) && v.TryGetInt32(out int i))
            return i;
        return fallback;
    }
}

// ── Minimal INI reader ────────────────────────────────────────

internal sealed class IniReader
{
    private readonly Dictionary<string, Dictionary<string, string>> _data
        = new(StringComparer.OrdinalIgnoreCase);

    public static IniReader Read(string path)
    {
        var reader = new IniReader();
        string currentSection = "";

        foreach (var rawLine in File.ReadAllLines(path, System.Text.Encoding.UTF8))
        {
            string line = StripComment(rawLine).Trim();
            if (string.IsNullOrEmpty(line)) continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line[1..^1].Trim();
                if (!reader._data.ContainsKey(currentSection))
                    reader._data[currentSection] = new Dictionary<string, string>(
                        StringComparer.OrdinalIgnoreCase);
                continue;
            }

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

    private static string StripComment(string line)
    {
        int eq = line.IndexOf('=');
        if (eq < 0)
        {
            int c = IndexOfCommentChar(line, 0);
            return c >= 0 ? line[..c] : line;
        }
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
