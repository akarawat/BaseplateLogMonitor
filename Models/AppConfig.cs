using IniParser;
using IniParser.Model;

namespace BaseplateLogMonitor.Models;

/// <summary>
/// Reads and holds all settings from config.ini.
/// </summary>
public class AppConfig
{
    // ── Database ──────────────────────────────────────────────
    public string Server              { get; private set; } = "btdb04";
    public int    Port                { get; private set; } = 1433;
    public string Database            { get; private set; } = "DBHookParing";
    public string User                { get; private set; } = "usrhookparing";
    public string Password            { get; private set; } = "";
    public int    ConnectionTimeout   { get; private set; } = 30;
    public int    CommandTimeout      { get; private set; } = 60;

    // ── Monitor ───────────────────────────────────────────────
    public string LogFolder           { get; private set; } = @"C:\WORKS\Baseplate\RawData\measured data";
    public int    CheckIntervalMinutes{ get; private set; } = 5;
    public string FilePattern         { get; private set; } = "*.csv";
    public int    LookbackDays        { get; private set; } = 1;

    // ── Application Logging ───────────────────────────────────
    public string AppLogFolder        { get; private set; } = @"C:\WORKS\Baseplate\AppLogs";
    public int    LogRetentionDays    { get; private set; } = 30;

    // ── Derived ───────────────────────────────────────────────
    public string ConnectionString => 
        $"Server={Server},{Port};Database={Database};User Id={User};Password={Password};" +
        $"Connect Timeout={ConnectionTimeout};TrustServerCertificate=True;";

    // ─────────────────────────────────────────────────────────

    private static readonly string ConfigPath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini");

    public static AppConfig Load()
    {
        var cfg = new AppConfig();
        if (!File.Exists(ConfigPath))
            return cfg;

        var parser = new FileIniDataParser();
        IniData data = parser.ReadFile(ConfigPath, System.Text.Encoding.UTF8);

        // Database
        cfg.Server            = Get(data, "Database", "Server",              cfg.Server);
        cfg.Port              = GetInt(data, "Database", "Port",             cfg.Port);
        cfg.Database          = Get(data, "Database", "Database",            cfg.Database);
        cfg.User              = Get(data, "Database", "User",                cfg.User);
        cfg.Password          = Get(data, "Database", "Password",            cfg.Password);
        cfg.ConnectionTimeout = GetInt(data, "Database", "ConnectionTimeoutSec", cfg.ConnectionTimeout);
        cfg.CommandTimeout    = GetInt(data, "Database", "CommandTimeoutSec",    cfg.CommandTimeout);

        // Monitor
        cfg.LogFolder            = Get(data, "Monitor", "LogFolder",         cfg.LogFolder);
        cfg.CheckIntervalMinutes = GetInt(data, "Monitor", "CheckIntervalMinutes", cfg.CheckIntervalMinutes);
        cfg.FilePattern          = Get(data, "Monitor", "FilePattern",       cfg.FilePattern);
        cfg.LookbackDays         = GetInt(data, "Monitor", "LookbackDays",   cfg.LookbackDays);

        // Logging
        cfg.AppLogFolder      = Get(data, "Logging", "AppLogFolder",         cfg.AppLogFolder);
        cfg.LogRetentionDays  = GetInt(data, "Logging", "LogRetentionDays",  cfg.LogRetentionDays);

        // Clamp minimum interval to 1 minute
        if (cfg.CheckIntervalMinutes < 1) cfg.CheckIntervalMinutes = 1;

        return cfg;
    }

    // ── helpers ───────────────────────────────────────────────

    private static string Get(IniData data, string section, string key, string fallback)
    {
        var v = data[section]?[key];
        return string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();
    }

    private static int GetInt(IniData data, string section, string key, int fallback)
    {
        var v = data[section]?[key];
        return int.TryParse(v?.Trim(), out int result) ? result : fallback;
    }
}
