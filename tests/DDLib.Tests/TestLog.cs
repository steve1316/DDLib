namespace DDLib.Tests;

/// <summary>Points `Log` at a temp file for one test and reads it back.</summary>
public sealed class TestLog : IDisposable
{
    /// <summary>Temp folder for this test.</summary>
    private readonly string _dir = Directory.CreateTempSubdirectory("ddlib_testlog_").FullName;

    /// <summary>Starts a fresh log in a temp folder.</summary>
    public TestLog() => Log.Init(Path);

    /// <summary>Log file path.</summary>
    public string Path => System.IO.Path.Combine(_dir, "ddlib.log");

    /// <summary>Everything logged so far.</summary>
    public string Text => File.ReadAllText(Path);

    /// <summary>Points `Log` at a discard file and deletes the temp folder.</summary>
    public void Dispose()
    {
        Log.Init(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ddlib_tests_discard.log"));
        Directory.Delete(_dir, true);
    }
}
