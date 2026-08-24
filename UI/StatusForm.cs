using BaseplateLogMonitor.Models;
using BaseplateLogMonitor.Services;

namespace BaseplateLogMonitor.UI;

/// <summary>
/// Popup window shown when user double-clicks the tray icon.
/// Displays monitoring status, DB connection, and last-cycle stats.
/// Form height is computed automatically from content so the Close button
/// is always fully visible.
/// </summary>
public class StatusForm : Form
{
    private readonly AppConfig _cfg;

    private readonly Label _lblDbStatus;
    private readonly Label _lblDbError;
    private readonly Label _lblLastCycle;
    private readonly Label _lblCycleStatus;
    private readonly Label _lblInserted;
    private readonly Label _lblSkipped;
    private readonly Label _lblNextCycle;
    private readonly Button _btnClose;

    private System.Windows.Forms.Timer _uiTimer = null!;

    // Margin below the last control before the form bottom
    private const int BottomPadding = 24;

    public StatusForm(AppConfig cfg, MonitorService monitor)
    {
        _cfg = cfg;

        // ── Form setup (size set at end after layout) ─────────
        Text = "Baseplate Log Monitor — Status";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(240, 244, 248);
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Font;

        // ── Build controls top-to-bottom, tracking Y ──────────
        int y = 20;

        AddSectionLabel("Database Connection", ref y);
        _lblDbStatus = AddRow("Status:", "", ref y, Color.Gray);
        _lblDbError = AddRow("Last Error:", "", ref y, Color.Red);

        y += 10;
        AddSectionLabel("Last Cycle", ref y);
        _lblLastCycle = AddRow("Ran at:", "", ref y, Color.Black);
        _lblCycleStatus = AddRow("Result:", "", ref y, Color.Black);
        _lblInserted = AddRow("Inserted (new):", "", ref y, Color.DarkGreen);
        _lblSkipped = AddRow("Skipped (dup):", "", ref y, Color.DarkGoldenrod);
        _lblNextCycle = AddRow("Next cycle in:", "", ref y, Color.Black);

        y += 10;
        AddSectionLabel("Configuration", ref y);
        AddStaticRow($"Folder:   {cfg.LogFolder}", ref y);
        AddStaticRow($"Interval: {cfg.CheckIntervalMinutes} min  |  Lookback: {cfg.LookbackDays} day(s)", ref y);

        // ── Close button ──────────────────────────────────────
        y += 16;
        _btnClose = new Button
        {
            Text = "Close",
            Location = new Point(170, y),
            Size = new Size(120, 30),
            FlatStyle = FlatStyle.Flat,
            Anchor = AnchorStyles.None
        };
        _btnClose.Click += (_, _) => Hide();
        Controls.Add(_btnClose);

        // ── Set form size to exactly fit all controls ─────────
        int totalHeight = y + 30 + BottomPadding; // button bottom + bottom margin
        ClientSize = new Size(460, totalHeight);

        // ── Auto-refresh timer ────────────────────────────────
        _uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _uiTimer.Tick += (_, _) => RefreshData(monitor);
        _uiTimer.Start();

        RefreshData(monitor);
    }

    // ── Public refresh (called by TrayApp on cycle complete) ──

    public void RefreshData(MonitorService monitor)
    {
        if (InvokeRequired) { Invoke(() => RefreshData(monitor)); return; }

        if (monitor.DbConnected)
        {
            _lblDbStatus.Text = "✔ Connected";
            _lblDbStatus.ForeColor = Color.DarkGreen;
            _lblDbError.Text = "";
        }
        else
        {
            _lblDbStatus.Text = "✘ Offline";
            _lblDbStatus.ForeColor = Color.Red;
            _lblDbError.Text = Truncate(monitor.DbLastError, 55);
        }

        _lblLastCycle.Text = monitor.LastCycleAt.HasValue
            ? monitor.LastCycleAt.Value.ToString("dd-MMM-yyyy HH:mm:ss")
            : "—";
        _lblCycleStatus.Text = monitor.LastCycleStatus;
        _lblInserted.Text = monitor.LastInserted.ToString();
        _lblSkipped.Text = monitor.LastSkipped.ToString();

        if (monitor.LastCycleAt.HasValue)
        {
            var remaining = monitor.LastCycleAt.Value
                .AddMinutes(_cfg.CheckIntervalMinutes) - DateTime.Now;
            _lblNextCycle.Text = remaining.TotalSeconds > 0
                ? $"{(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}"
                : "Soon...";
        }
    }

    // ── Layout helpers ────────────────────────────────────────

    private void AddSectionLabel(string text, ref int y)
    {
        Controls.Add(new Label
        {
            Text = text,
            Location = new Point(16, y),
            Size = new Size(430, 20),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 90, 160)
        });
        y += 24;
    }

    private Label AddRow(string caption, string value, ref int y, Color valueColor)
    {
        Controls.Add(new Label
        {
            Text = caption,
            Location = new Point(24, y),
            Size = new Size(140, 20),
            ForeColor = Color.FromArgb(80, 80, 80)
        });
        var lblVal = new Label
        {
            Text = value,
            Location = new Point(168, y),
            Size = new Size(280, 20),
            ForeColor = valueColor
        };
        Controls.Add(lblVal);
        y += 22;
        return lblVal;
    }

    private void AddStaticRow(string text, ref int y)
    {
        Controls.Add(new Label
        {
            Text = text,
            Location = new Point(24, y),
            Size = new Size(420, 20),
            ForeColor = Color.FromArgb(60, 60, 60)
        });
        y += 22;
    }

    private static string Truncate(string s, int max)
        => s.Length > max ? s[..max] + "…" : s;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _uiTimer?.Dispose();
        base.Dispose(disposing);
    }
}
