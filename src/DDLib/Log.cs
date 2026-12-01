namespace DDLib;

/// <summary>Writes `ddlib.log`. Safe to call from any thread, and never throws.</summary>
public static class Log
{
    /// <summary>Level names, indexed by level.</summary>
    private static readonly string[] LevelNames = ["INFO", "WARN", "ERROR"];

    /// <summary>Guards the file.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Current log file, or null before `Init`.</summary>
    private static string? s_path;

    /// <summary>Starts a new log. The previous one moves to `<path>.bak`.</summary>
    /// <param name="path">Log file path.</param>
    public static void Init(string path)
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(path)) File.Move(path, path + ".bak", true);
                File.WriteAllText(path, "");
                s_path = path;
            }
            catch
            {
                s_path = null;
            }
        }
    }

    /// <summary>Writes an info line from DDLib.</summary>
    /// <param name="msg">The message.</param>
    public static void Info(string msg) => Write("ddlib", 0, msg);

    /// <summary>Writes a warning line from DDLib.</summary>
    /// <param name="msg">The message.</param>
    public static void Warn(string msg) => Write("ddlib", 1, msg);

    /// <summary>Writes an error line from DDLib.</summary>
    /// <param name="msg">The message.</param>
    public static void Error(string msg) => Write("ddlib", 2, msg);

    /// <summary>Writes one line.</summary>
    /// <param name="source">Who wrote it: `ddlib` or a mod name.</param>
    /// <param name="level">0 info, 1 warn, 2 error. Other values count as error.</param>
    /// <param name="msg">The message.</param>
    public static void Write(string source, int level, string msg)
    {
        var name = level is >= 0 and <= 2 ? LevelNames[level] : LevelNames[2];
        var line = $"{DateTime.Now:HH:mm:ss.fff} [t{Environment.CurrentManagedThreadId}] [{source}] {name} {msg}\n";
        lock (Gate)
        {
            if (s_path == null) return;
            try
            {
                File.AppendAllText(s_path, line);
            }
            catch
            {
            }
        }
    }
}
