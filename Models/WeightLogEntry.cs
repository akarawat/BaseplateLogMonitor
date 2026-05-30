namespace BaseplateLogMonitor.Models;

/// <summary>
/// Represents one data row from the machine CSV log file.
/// </summary>
public class WeightLogEntry
{
    public DateOnly  LogDate     { get; set; }
    public TimeOnly  LogTime     { get; set; }
    public int       CalMP1      { get; set; }
    public int       CalMP4      { get; set; }
    public string    UserCode    { get; set; } = "";
    public string    SeriesNo    { get; set; } = "";
    public decimal   DiffMP1to4  { get; set; }
    public decimal   MP1         { get; set; }
    public decimal   MP4         { get; set; }
    public string    SourceFile  { get; set; } = "";
}
