using System.Diagnostics;

namespace LegionMarshal.Core.Logging;

/// <summary>
/// G-Helper style log: one line per entry in %AppData%\LegionMarshal\log.txt.
/// Each entry is appended and the file closed immediately, so a crash or power loss
/// keeps everything written up to that point.
/// </summary>
public static class Logger
{
    private const int MaxLines = 5000;
    private const int KeepLines = 3000;

    private static readonly object Lock = new();
    private static int _writesSinceTrim;

    public static string LogFile { get; private set; } = Paths.LogFile;

    /// <summary>Redirects the log (used by unit tests).</summary>
    internal static void SetLogFile(string path) => LogFile = path;

    public static void WriteLine(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}: {message}";
        Debug.WriteLine(line);

        lock (Lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
                File.AppendAllText(LogFile, line + Environment.NewLine);

                if (++_writesSinceTrim >= 200)
                {
                    _writesSinceTrim = 0;
                    TrimUnlocked();
                }
            }
            catch
            {
                // Logging must never take the app down.
            }
        }
    }

    public static void Error(string message, Exception ex) => WriteLine($"ERROR {message}: {ex}");

    public static string[] Tail(int lines)
    {
        lock (Lock)
        {
            try
            {
                if (!File.Exists(LogFile)) return [];
                var all = File.ReadAllLines(LogFile);
                return all.Skip(Math.Max(0, all.Length - lines)).ToArray();
            }
            catch
            {
                return [];
            }
        }
    }

    private static void TrimUnlocked()
    {
        var all = File.ReadAllLines(LogFile);
        if (all.Length <= MaxLines) return;
        File.WriteAllLines(LogFile, all.Skip(all.Length - KeepLines));
    }
}
