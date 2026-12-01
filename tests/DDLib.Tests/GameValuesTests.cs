using System.Runtime.InteropServices;
using DDLib.Game;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the store that saves, writes and restores game values.</summary>
public sealed unsafe class GameValuesTests : IDisposable
{
    /// <summary>Two stand-in ints, both 7 at the start.</summary>
    private readonly int* _mem = (int*)NativeMemory.AllocZeroed(8);

    /// <summary>Log for warning checks.</summary>
    private readonly TestLog _log = new();

    /// <summary>Sets both ints to 7.</summary>
    public GameValuesTests()
    {
        _mem[0] = 7;
        _mem[1] = 7;
    }

    /// <summary>Frees the memory and the log.</summary>
    public void Dispose()
    {
        NativeMemory.Free(_mem);
        _log.Dispose();
    }

    /// <summary>Writes an int through the store.</summary>
    /// <param name="v">The store.</param>
    /// <param name="mod">Mod handle.</param>
    /// <param name="i">Which int.</param>
    /// <param name="value">New value.</param>
    private void Put(GameValues v, nint mod, int i, int value) => v.Write(mod, $"int{i}", (nint)(_mem + i), BitConverter.GetBytes(value));

    /// <summary>The first-seen value comes back on reset, however many writes came between.</summary>
    [Fact]
    public void Write_SavesFirstValue_ResetRestoresIt()
    {
        var v = new GameValues();
        var mod = ModRegistry.Add("a");
        Put(v, mod, 0, 9);
        Put(v, mod, 0, 11);
        Assert.Equal(11, _mem[0]);
        Assert.True(v.Reset((nint)_mem));
        Assert.Equal(7, _mem[0]);
    }

    /// <summary>A second mod's write wins and is logged, and reset still gives the game's value.</summary>
    [Fact]
    public void Write_OtherMod_LogsWarningLastWins()
    {
        var v = new GameValues();
        var a = ModRegistry.Add("moda");
        var b = ModRegistry.Add("modb");
        Put(v, a, 0, 9);
        Put(v, b, 0, 11);
        Assert.Equal(11, _mem[0]);
        var warns = _log.Text.Split('\n').Where(l => l.Contains("WARN") && l.Contains("moda") && l.Contains("modb") && l.Contains("int0")).ToList();
        Assert.Single(warns);
        v.Reset((nint)_mem);
        Assert.Equal(7, _mem[0]);
    }

    /// <summary>The same mod writing twice logs nothing.</summary>
    [Fact]
    public void Write_SameModTwice_NoWarning()
    {
        var v = new GameValues();
        var a = ModRegistry.Add("modc");
        Put(v, a, 0, 9);
        Put(v, a, 0, 10);
        Assert.DoesNotContain("WARN", _log.Text);
    }

    /// <summary>Restore puts back every value and empties the store.</summary>
    [Fact]
    public void RestoreAll_RestoresEverything_AndClears()
    {
        var v = new GameValues();
        var mod = ModRegistry.Add("d");
        Put(v, mod, 0, 1);
        Put(v, mod, 1, 2);
        Assert.Equal(2, v.Count);
        Assert.Equal(2, v.RestoreAll());
        Assert.Equal(7, _mem[0]);
        Assert.Equal(7, _mem[1]);
        Assert.Equal(0, v.Count);
    }

    /// <summary>Resetting something never written does nothing.</summary>
    [Fact]
    public void Reset_Unknown_ReturnsFalse()
    {
        Assert.False(new GameValues().Reset((nint)_mem));
    }
}
