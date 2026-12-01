using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for `ModLoader`.</summary>
public sealed unsafe class ModLoaderTests : IDisposable
{
    /// <summary>Log for this test.</summary>
    private readonly TestLog _log = new();

    /// <summary>Temp folder for fake mods.</summary>
    private readonly string _dir = Directory.CreateTempSubdirectory("ddlib_loader_").FullName;

    /// <summary>Cleans up.</summary>
    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_dir, true);
    }

    /// <summary>A file that is not a real DLL is skipped and logged, and the next mod is still tried.</summary>
    [Fact]
    public void LoadAll_NotADll_SkipsAndLogs()
    {
        var bad = Path.Combine(_dir, "bad.dll");
        File.WriteAllText(bad, "not a dll");
        var missing = Path.Combine(_dir, "missing.dll");
        var bus = new EventBus();
        ModDll[] mods = [new(_dir, "bad", bad, false), new(_dir, "missing", missing, true)];

        var loaded = ModLoader.LoadAll(mods, HostApi.Create(bus, () => -1), bus);

        Assert.Equal(0, loaded);
        Assert.Contains("bad.dll", _log.Text);
        Assert.Contains("missing.dll", _log.Text);
    }
}
