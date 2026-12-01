using DDLib.Game;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for combining mods' roster bonuses and caps.</summary>
public sealed class RosterTests
{
    /// <summary>With no mod slots, the game's value passes through.</summary>
    [Fact]
    public void Apply_NoSlots_ReturnsGame()
    {
        Assert.Equal(10u, new RosterSlots().Apply(10));
    }

    /// <summary>Bonuses from different mods add up.</summary>
    [Fact]
    public void Apply_BonusesAdd()
    {
        var s = new RosterSlots();
        s.SetBonus(1, 2);
        s.SetBonus(2, 3);
        Assert.Equal(15u, s.Apply(10));
    }

    /// <summary>A mod setting its bonus again replaces its own bonus.</summary>
    [Fact]
    public void SetBonus_SameMod_Replaces()
    {
        var s = new RosterSlots();
        s.SetBonus(1, 2);
        s.SetBonus(1, 5);
        Assert.Equal(15u, s.Apply(10));
    }

    /// <summary>The highest cap replaces the game's value, then bonuses add.</summary>
    [Fact]
    public void Apply_HighestCapWins()
    {
        var s = new RosterSlots();
        s.SetCap(1, 20);
        s.SetCap(2, 30);
        s.SetBonus(3, 2);
        Assert.Equal(32u, s.Apply(10));
    }

    /// <summary>A big negative bonus stops at 1 instead of wrapping.</summary>
    [Fact]
    public void Apply_NegativeNeverBelowOne()
    {
        var s = new RosterSlots();
        s.SetBonus(1, -50);
        Assert.Equal(1u, s.Apply(10));
    }

    /// <summary>Huge bonuses stop at the top of `uint`.</summary>
    [Fact]
    public void Apply_HugeNeverWraps()
    {
        var s = new RosterSlots();
        s.SetBonus(1, int.MaxValue);
        s.SetBonus(2, int.MaxValue);
        s.SetCap(3, int.MaxValue);
        Assert.Equal(uint.MaxValue, s.Apply(10));
    }

    /// <summary>A cap of 0 clears that mod's cap.</summary>
    [Fact]
    public void SetCap_Zero_Clears()
    {
        var s = new RosterSlots();
        s.SetCap(1, 20);
        s.SetCap(1, 0);
        Assert.Equal(10u, s.Apply(10));
    }

    /// <summary>Clear drops every slot.</summary>
    [Fact]
    public void Clear_RemovesAll()
    {
        var s = new RosterSlots();
        s.SetCap(1, 20);
        s.SetBonus(2, 3);
        s.Clear();
        Assert.Equal(10u, s.Apply(10));
    }
}
