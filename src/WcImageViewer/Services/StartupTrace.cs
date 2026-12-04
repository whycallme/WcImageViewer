using System.Diagnostics;
using System.IO;

namespace WcImageViewer.Services;

/// <summary>
/// Appends timestamped milestones (ms since process start) to a log file, so UI stalls on
/// startup can be located from a single run. The file is replaced at the first mark of each process.
/// Off by default; set the environment variable WCIV_TRACE=1 to enable it.
/// </summary>
public static class StartupTrace
{
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WcImageViewer",
        "logs",
        "startup-trace.log");

    private static readonly bool Enabled = Environment.GetEnvironmentVariable("WCIV_TRACE") == "1";
    private static bool _started;
    private static readonly object Gate = new();

    public static void Mark(string label)
    {
        if (!Enabled)
        {
            return;
        }

        try
        {
            var ms = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
            var line = $"{ms,8:F0} ms  {label}{Environment.NewLine}";
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                if (!_started)
                {
                    File.WriteAllText(LogPath, line);
                    _started = true;
                }
                else
                {
                    File.AppendAllText(LogPath, line);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
