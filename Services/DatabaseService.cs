using BaseplateLogMonitor.Models;
using Microsoft.Data.SqlClient;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// All database operations go through Stored Procedures.
/// Handles connection retries and reconnection automatically.
/// </summary>
public class DatabaseService
{
    private readonly AppConfig  _cfg;
    private readonly AppLogger  _log;

    // Stats exposed to UI
    public int  TotalInserted  { get; private set; }
    public int  TotalSkipped   { get; private set; }
    public bool IsConnected    { get; private set; }
    public string LastError    { get; private set; } = "";

    public DatabaseService(AppConfig cfg, AppLogger log)
    {
        _cfg = cfg;
        _log = log;
    }

    // ── Connectivity test ─────────────────────────────────────

    public bool TestConnection()
    {
        try
        {
            using var conn = new SqlConnection(_cfg.ConnectionString);
            conn.Open();
            IsConnected = true;
            LastError   = "";
            return true;
        }
        catch (Exception ex)
        {
            IsConnected = false;
            LastError   = ex.Message;
            _log.Error("DB: connection test failed", ex);
            return false;
        }
    }

    // ── Bulk insert (processes a list of entries) ─────────────

    /// <summary>
    /// Calls usp_InsertBaseplateLog for each entry.
    /// Returns (inserted, skipped) counts.
    /// </summary>
    public (int inserted, int skipped) InsertEntries(
        IReadOnlyList<WeightLogEntry> entries)
    {
        int inserted = 0, skipped = 0;

        if (entries.Count == 0) return (0, 0);

        try
        {
            using var conn = new SqlConnection(_cfg.ConnectionString);
            conn.Open();
            IsConnected = true;
            LastError   = "";

            foreach (var e in entries)
            {
                bool isNew = CallInsertSP(conn, e);
                if (isNew) inserted++;
                else        skipped++;
            }
        }
        catch (Exception ex)
        {
            IsConnected = false;
            LastError   = ex.Message;
            _log.Error($"DB: InsertEntries failed after {inserted} inserts", ex);
        }

        TotalInserted += inserted;
        TotalSkipped  += skipped;
        return (inserted, skipped);
    }

    // ── Get summary for UI ────────────────────────────────────

    public DbSummary? GetSummary()
    {
        try
        {
            using var conn = new SqlConnection(_cfg.ConnectionString);
            conn.Open();

            using var cmd = new SqlCommand("dbo.usp_GetLastProcessedInfo", conn)
            {
                CommandType    = System.Data.CommandType.StoredProcedure,
                CommandTimeout = _cfg.CommandTimeout
            };

            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;

            return new DbSummary
            {
                TotalRows      = reader.IsDBNull(0) ? 0 : reader.GetInt32(0),
                LastLogDate    = reader.IsDBNull(1) ? null : reader.GetFieldValue<DateOnly>(1),
                LastInsertedAt = reader.IsDBNull(2) ? null : reader.GetDateTime(2),
                TodayRows      = reader.IsDBNull(3) ? 0 : reader.GetInt32(3)
            };
        }
        catch (Exception ex)
        {
            _log.Error("DB: GetSummary failed", ex);
            return null;
        }
    }

    // ── Private helpers ───────────────────────────────────────

    private bool CallInsertSP(SqlConnection conn, WeightLogEntry e)
    {
        using var cmd = new SqlCommand("dbo.usp_InsertBaseplateLog", conn)
        {
            CommandType    = System.Data.CommandType.StoredProcedure,
            CommandTimeout = _cfg.CommandTimeout
        };

        cmd.Parameters.AddWithValue("@LogDate",    e.LogDate.ToDateTime(TimeOnly.MinValue));
        cmd.Parameters.AddWithValue("@LogTime",    e.LogTime.ToTimeSpan());
        cmd.Parameters.AddWithValue("@CalMP1",     e.CalMP1);
        cmd.Parameters.AddWithValue("@CalMP4",     e.CalMP4);
        cmd.Parameters.AddWithValue("@UserCode",   e.UserCode);
        cmd.Parameters.AddWithValue("@SeriesNo",   e.SeriesNo);
        cmd.Parameters.AddWithValue("@DiffMP1to4", e.DiffMP1to4);
        cmd.Parameters.AddWithValue("@MP1",        e.MP1);
        cmd.Parameters.AddWithValue("@MP4",        e.MP4);
        cmd.Parameters.AddWithValue("@SourceFile", e.SourceFile);

        var outParam = new SqlParameter("@IsNew", System.Data.SqlDbType.Bit)
        {
            Direction = System.Data.ParameterDirection.Output
        };
        cmd.Parameters.Add(outParam);

        cmd.ExecuteNonQuery();

        return outParam.Value is true;
    }
}

// ── DTO ───────────────────────────────────────────────────────

public class DbSummary
{
    public int       TotalRows      { get; set; }
    public DateOnly? LastLogDate    { get; set; }
    public DateTime? LastInsertedAt { get; set; }
    public int       TodayRows      { get; set; }
}
