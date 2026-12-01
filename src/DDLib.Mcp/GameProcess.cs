using System.Diagnostics;

namespace DDLib.Mcp;

/// <summary>Starts and closes the game process, and reads ddlib's log.</summary>
/// <param name="gameDir">The game's root folder, the one that holds `_windows` and `ddlib.log`.</param>
public sealed class GameProcess(string gameDir)
{
    /// <summary>The game's process name.</summary>
    private const string ProcessName = "Darkest";

    /// <summary>The game's Steam app id. With it set, the game runs without going through the Steam client.</summary>
    private const string SteamAppId = "262060";

    /// <summary>How long to wait for the game to close on its own before killing it.</summary>
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(10);

    /// <summary>Launch arguments. Only the intro skip. Never `-forcetown`, which drops a loaded save's dungeon run.</summary>
    public static string[] LaunchArgs { get; } = ["-skipfeflowintro"];

    /// <summary>True while a game process exists.</summary>
    public bool IsRunning
    {
        get
        {
            var found = Running();
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }
    }

    /// <summary>Running game processes.</summary>
    /// <returns>Every process named `Darkest`.</returns>
    private static Process[] Running() => Process.GetProcessesByName(ProcessName);

    /// <summary>Starts the game from its root folder.</summary>
    /// <exception cref="InvalidOperationException">If the game is already running.</exception>
    public void Start()
    {
        if (IsRunning) throw new InvalidOperationException("the game is already running");

        // Shell launch, so the game does not inherit this server's stdout, which is the MCP channel. It inherits the environment, so set the app id here.
        Environment.SetEnvironmentVariable("SteamAppId", SteamAppId);
        var info = new ProcessStartInfo(Path.Combine(gameDir, "_windows", "win64", "Darkest.exe")) { UseShellExecute = true, WorkingDirectory = gameDir };
        foreach (var arg in LaunchArgs) info.ArgumentList.Add(arg);
        Process.Start(info)?.Dispose();
    }

    /// <summary>Asks the game to close, then kills it if it is still there after 10 s.</summary>
    /// <returns>When every game process is gone.</returns>
    public async Task Close()
    {
        foreach (var p in Running())
        {
            using (p)
            {
                p.CloseMainWindow();
                using var cts = new CancellationTokenSource(CloseWait);
                try
                {
                    await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    p.Kill();
                    await p.WaitForExitAsync().ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>The last lines of `ddlib.log`, optionally only those that contain some text.</summary>
    /// <param name="lines">How many lines to return at most.</param>
    /// <param name="filter">Text a line must contain, ignoring case. Null keeps every line.</param>
    /// <returns>The lines joined with newlines, or a note if there is no log.</returns>
    public string LogTail(int lines, string? filter)
    {
        var path = Path.Combine(gameDir, "ddlib.log");
        if (!File.Exists(path)) return $"no log at {path}";

        // The game keeps the log open for writing, so open it shared.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var all = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0);
        if (!string.IsNullOrEmpty(filter)) all = all.Where(l => l.Contains(filter, StringComparison.OrdinalIgnoreCase));
        return string.Join('\n', all.TakeLast(Math.Max(lines, 1)));
    }
}
