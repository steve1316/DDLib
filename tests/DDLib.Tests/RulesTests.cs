using System.Runtime.InteropServices;
using DDLib.Game;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for reading and writing rules in the game's `_Rules` object.</summary>
public sealed unsafe class RulesTests : IDisposable
{
    /// <summary>Stand-in for `_Rules`.</summary>
    private readonly nint _rules = (nint)NativeMemory.AllocZeroed(0x100);

    /// <summary>Stand-in game image holding the store code at small RVAs.</summary>
    private readonly nint _image = (nint)NativeMemory.AllocZeroed(0x100);

    /// <summary>One entry of each type. The bytes only need to match the fake image.</summary>
    private static readonly RuleEntry[] Table =
    [
        new("f", RuleType.Float, 0x10, 0x10, [0xF3, 0x0F, 0x11, 0x05, 0x01, 0x02, 0x03, 0x04]),
        new("i", RuleType.Int, 0x20, 0x20, [0x89, 0x05, 0x01, 0x02, 0x03, 0x04]),
        new("b", RuleType.Bool, 0x30, 0x30, [0x0F, 0x94, 0x05, 0x01, 0x02, 0x03, 0x04]),
    ];

    /// <summary>Mod handle for writes.</summary>
    private readonly nint _mod = ModRegistry.Add("rulestest");

    /// <summary>Log for the mismatch check.</summary>
    private readonly TestLog _log = new();

    /// <summary>True while the fake campaign is loaded.</summary>
    private bool _inCampaign = true;

    /// <summary>Puts the starting values and the store code in place.</summary>
    public RulesTests()
    {
        *(float*)(_rules + 0x10) = 1.5f;
        *(int*)(_rules + 0x20) = 3;
        *(byte*)(_rules + 0x30) = 1;
        foreach (var e in Table) e.StoreBytes.CopyTo(new Span<byte>((void*)(_image + e.StoreRva), e.StoreBytes.Length));
    }

    /// <summary>Frees the stand-ins.</summary>
    public void Dispose()
    {
        NativeMemory.Free((void*)_rules);
        NativeMemory.Free((void*)_image);
        _log.Dispose();
    }

    /// <summary>Makes rules over the fake image.</summary>
    /// <returns>The rules.</returns>
    private Rules Make() => Rules.Create(new GameImage(_image, Addresses.GameTimestamp), _rules, Table, new GameValues(), () => _inCampaign);

    /// <summary>Each type reads as its value.</summary>
    [Fact]
    public void TryGet_EachType_ReadsValue()
    {
        var r = Make();
        Assert.Equal(ValueStatus.Ok, r.TryGet("f", out var f));
        Assert.Equal(1.5, f);
        Assert.Equal(ValueStatus.Ok, r.TryGet("i", out var i));
        Assert.Equal(3, i);
        Assert.Equal(ValueStatus.Ok, r.TryGet("b", out var b));
        Assert.Equal(1, b);
    }

    /// <summary>Ints round half away from zero.</summary>
    [Fact]
    public void Set_Int_Rounds()
    {
        Assert.Equal(ValueStatus.Ok, Make().Set(_mod, "i", 2.5));
        Assert.Equal(3, *(int*)(_rules + 0x20));
        Assert.Equal(ValueStatus.Ok, Make().Set(_mod, "i", -2.5));
        Assert.Equal(-3, *(int*)(_rules + 0x20));
    }

    /// <summary>An int outside int32 is refused.</summary>
    [Fact]
    public void Set_Int_TooBig_IsBadValue()
    {
        Assert.Equal(ValueStatus.BadValue, Make().Set(_mod, "i", 3e9));
        Assert.Equal(3, *(int*)(_rules + 0x20));
    }

    /// <summary>Bools take only 0 and 1.</summary>
    [Fact]
    public void Set_Bool_Two_IsBadValue()
    {
        var r = Make();
        Assert.Equal(ValueStatus.BadValue, r.Set(_mod, "b", 2));
        Assert.Equal(ValueStatus.Ok, r.Set(_mod, "b", 0));
        Assert.Equal(0, *(byte*)(_rules + 0x30));
    }

    /// <summary>NaN, infinity and floats too big for a float are refused.</summary>
    [Fact]
    public void Set_NaN_IsBadValue()
    {
        var r = Make();
        Assert.Equal(ValueStatus.BadValue, r.Set(_mod, "f", double.NaN));
        Assert.Equal(ValueStatus.BadValue, r.Set(_mod, "f", double.PositiveInfinity));
        Assert.Equal(ValueStatus.BadValue, r.Set(_mod, "f", 1e300));
        Assert.Equal(1.5f, *(float*)(_rules + 0x10));
    }

    /// <summary>Reset puts the game's value back.</summary>
    [Fact]
    public void Set_ThenReset_RestoresOriginal()
    {
        var r = Make();
        Assert.Equal(ValueStatus.Ok, r.Set(_mod, "f", 4));
        Assert.Equal(4f, *(float*)(_rules + 0x10));
        Assert.Equal(ValueStatus.Ok, r.Reset("f"));
        Assert.Equal(1.5f, *(float*)(_rules + 0x10));
        Assert.Equal(ValueStatus.Ok, r.Reset("f"));
    }

    /// <summary>Before a campaign loads, nothing is read or written.</summary>
    [Fact]
    public void Set_NoCampaign_ReturnsNoCampaign_WritesNothing()
    {
        _inCampaign = false;
        var r = Make();
        Assert.Equal(ValueStatus.NoCampaign, r.Set(_mod, "f", 4));
        Assert.Equal(ValueStatus.NoCampaign, r.TryGet("f", out _));
        Assert.Equal(1.5f, *(float*)(_rules + 0x10));
    }

    /// <summary>One changed store turns off only its own key, and the log names it.</summary>
    [Fact]
    public void Create_OneBadStore_OnlyThatKeyOff()
    {
        *(byte*)(_image + 0x20) = 0xCC;
        var r = Make();
        Assert.Equal(ValueStatus.Off, r.TryGet("i", out _));
        Assert.Equal(ValueStatus.Off, r.Set(_mod, "i", 1));
        Assert.Equal(ValueStatus.Ok, r.TryGet("f", out _));
        Assert.Equal(2, r.Keys.Count);
        Assert.Single(_log.Text.Split('\n'), l => l.Contains("WARN") && l.Contains(" i "));
        Assert.Contains("rules: 2 of 3 keys on", _log.Text);
    }

    /// <summary>An unknown build turns every key off.</summary>
    [Fact]
    public void Create_UnknownBuild_AllOff()
    {
        var r = Rules.Create(new GameImage(_image, 1), _rules, Table, new GameValues(), () => true);
        Assert.Empty(r.Keys);
        Assert.Equal(ValueStatus.Off, r.TryGet("f", out _));
    }

    /// <summary>An unknown key says so, even before a campaign.</summary>
    [Fact]
    public void Unknown_Key_IsUnknown()
    {
        _inCampaign = false;
        Assert.Equal(ValueStatus.Unknown, Make().TryGet("nope", out _));
        Assert.Equal(ValueStatus.Unknown, Make().Reset("nope"));
    }
}
