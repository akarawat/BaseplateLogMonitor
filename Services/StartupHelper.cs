using System.Runtime.InteropServices;

namespace BaseplateLogMonitor.Services;

/// <summary>
/// Manages auto-start via Windows Startup folder shortcut.
/// Works without admin rights (per-user startup).
/// </summary>
public static class StartupHelper
{
    private static readonly string StartupFolder =
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    private static readonly string ShortcutPath =
        Path.Combine(StartupFolder, "BaseplateLogMonitor.lnk");

    private static readonly string ExePath =
        Environment.ProcessPath ?? Application.ExecutablePath;

    public static bool IsRegistered()
        => File.Exists(ShortcutPath);

    public static void Register()
    {
        if (IsRegistered()) return;
        CreateShortcut(ShortcutPath, ExePath,
            AppDomain.CurrentDomain.BaseDirectory,
            "Baseplate Log Monitor");
    }

    public static void Unregister()
    {
        if (File.Exists(ShortcutPath))
            File.Delete(ShortcutPath);
    }

    // ── Windows Shell shortcut via COM ────────────────────────
    // Requires Windows (no external NuGet needed on .NET 8 WinForms)

    private static void CreateShortcut(
        string shortcutPath, string targetPath,
        string workingDir,   string description)
    {
        // Use VBScript-compatible COM: WScript.Shell
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;

        dynamic shell    = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath       = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.Description      = description;
        shortcut.WindowStyle      = 7; // Minimised
        shortcut.Save();

        Marshal.ReleaseComObject(shortcut);
        Marshal.ReleaseComObject(shell);
    }
}
