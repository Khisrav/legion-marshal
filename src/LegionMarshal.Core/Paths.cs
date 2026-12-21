namespace LegionMarshal.Core;

/// <summary>All files Legion Marshal writes live under %AppData%\LegionMarshal.</summary>
public static class Paths
{
    /// <summary>Developer aid: LEGIONMARSHAL_DATA points test runs at another folder, away from the real settings.</summary>
    public static string AppDataDir { get; } = Environment.GetEnvironmentVariable("LEGIONMARSHAL_DATA") is { Length: > 0 } dir
        ? dir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LegionMarshal");

    public static string ConfigFile => Path.Combine(AppDataDir, "config.json");

    public static string LogFile => Path.Combine(AppDataDir, "log.txt");

    /// <summary>Data folder of the LLT library (its settings and trace logs), redirected by PATCH-001.</summary>
    public static string LltDataDir => Path.Combine(AppDataDir, "llt");

    public static string DiagnosticsDir => Path.Combine(AppDataDir, "diag");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(AppDataDir);
        Directory.CreateDirectory(LltDataDir);
        Directory.CreateDirectory(DiagnosticsDir);
    }
}
