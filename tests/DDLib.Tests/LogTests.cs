using System.Text.RegularExpressions;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for `Log`.</summary>
public sealed class LogTests : IDisposable
{
    /// <summary>Pattern every log line must match.</summary>
    private const string LinePattern = @"^\d\d:\d\d:\d\d\.\d{3} \[t\d+\] \[[^\]]+\] (INFO|WARN|ERROR) .*$";

    /// <summary>Temp folder for this test.</summary>
    private readonly string _dir = Directory.CreateTempSubdirectory("ddlib_log_").FullName;

    /// <summary>Log file path inside the temp folder.</summary>
    private string LogPath => Path.Combine(_dir, "ddlib.log");

    /// <summary>Deletes the temp folder.</summary>
    public void Dispose()
    {
        Log.Init(Path.Combine(Path.GetTempPath(), "ddlib_tests_discard.log"));
        Directory.Delete(_dir, true);
    }

    /// <summary>The old log moves to `.bak` and the new log starts empty.</summary>
    [Fact]
    public void Init_MovesOldLogToBak()
    {
        File.WriteAllText(LogPath, "old run\n");

        Log.Init(LogPath);

        Assert.Equal("old run\n", File.ReadAllText(LogPath + ".bak"));
        Assert.Equal("", File.ReadAllText(LogPath));
    }

    /// <summary>A line has the time, thread, source, level and message.</summary>
    [Fact]
    public void Write_UsesLineFormat()
    {
        Log.Init(LogPath);

        Log.Write("mymod", 1, "hello");

        var line = Assert.Single(File.ReadAllLines(LogPath));
        Assert.Matches(@"^\d\d:\d\d:\d\d\.\d{3} \[t\d+\] \[mymod\] WARN hello$", line);
    }

    /// <summary>Lines from many threads never mix.</summary>
    [Fact]
    public void Write_FromManyThreads_KeepsLinesWhole()
    {
        Log.Init(LogPath);

        var threads = Enumerable.Range(0, 4).Select(t => new Thread(() =>
        {
            for (var i = 0; i < 100; i++) Log.Info($"thread {t} line {i}");
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        var lines = File.ReadAllLines(LogPath);
        Assert.Equal(400, lines.Length);
        Assert.All(lines, l => Assert.Matches(LinePattern, l));
    }
}
