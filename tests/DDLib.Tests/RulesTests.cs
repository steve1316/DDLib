using System.Runtime.InteropServices;
using DDLib.Game;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for reading rules out of the game's `_Rules` object.</summary>
public sealed unsafe class RulesTests : IDisposable
{
    /// <summary>Stand-in for `_Rules`, with 1.5 stored as `time_scale_combat`.</summary>
    private readonly nint _rules = (nint)NativeMemory.AllocZeroed(0x800);

    /// <summary>Puts the test value in place.</summary>
    public RulesTests() => *(float*)(_rules + 0x75c) = 1.5f;

    /// <summary>Frees the stand-in.</summary>
    public void Dispose() => NativeMemory.Free((void*)_rules);

    /// <summary>A known rule is the float at its offset.</summary>
    [Fact]
    public void Read_KnownRule_ReadsFloatAtOffset()
    {
        Assert.Equal(1.5f, new Rules(_rules, true).Read("time_scale_combat"));
    }

    /// <summary>An unknown rule name gives null.</summary>
    [Fact]
    public void Read_Unknown_ReturnsNull()
    {
        Assert.Null(new Rules(_rules, true).Read("nope"));
    }

    /// <summary>A reader whose bytes did not match reads nothing.</summary>
    [Fact]
    public void Read_NotVerified_ReturnsNull()
    {
        Assert.Null(new Rules(_rules, false).Read("time_scale_combat"));
    }
}
