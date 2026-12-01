using DDLib.Game;
using Iced.Intel;
using Xunit;

namespace DDLib.Tests;

/// <summary>Checks the generated rule table against itself, so a bad generator run fails here before it reaches the game.</summary>
public sealed class RuleTableTests
{
    /// <summary>Each key appears once.</summary>
    [Fact]
    public void RuleTable_HasNoDuplicateKeys()
    {
        Assert.Equal(Addresses.RuleTable.Count, Addresses.RuleTable.Select(e => e.Key).Distinct().Count());
    }

    /// <summary>Each entry's store instruction writes to `_Rules` plus its offset, with the instruction its type needs.</summary>
    [Fact]
    public void RuleTable_StoreTargetsItsOffset()
    {
        foreach (var e in Addresses.RuleTable)
        {
            var decoder = Decoder.Create(64, new ByteArrayCodeReader(e.StoreBytes), (ulong)e.StoreRva);
            var ins = decoder.Decode();
            Assert.True(ins.Length == e.StoreBytes.Length, $"{e.Key}: store bytes are not one instruction");
            Assert.True(ins.IsIPRelativeMemoryOperand, $"{e.Key}: not a RIP-relative store");
            Assert.Equal(OpKind.Memory, ins.Op0Kind);
            Assert.Equal((ulong)(Addresses.RulesRva + e.Offset), ins.IPRelativeMemoryAddress);
            var ok = e.Type switch
            {
                RuleType.Float => ins.Mnemonic == Mnemonic.Movss,
                RuleType.Int => ins.Mnemonic == Mnemonic.Mov && ins.MemorySize == MemorySize.UInt32,
                RuleType.Bool => ins.Mnemonic == Mnemonic.Sete,
                _ => false,
            };
            Assert.True(ok, $"{e.Key}: {ins.Mnemonic} does not fit {e.Type}");
        }
    }

    /// <summary>Every offset lies inside `_Rules`.</summary>
    [Fact]
    public void RuleTable_OffsetsInsideRules()
    {
        Assert.All(Addresses.RuleTable, e => Assert.InRange(e.Offset, 0, 0x900));
    }

    /// <summary>Keys Megamod uses are there with the right type.</summary>
    [Fact]
    public void RuleTable_HasKnownKeys()
    {
        var t = Addresses.RuleTable.ToDictionary(e => e.Key);
        Assert.Equal(RuleType.Float, t["time_scale_combat"].Type);
        Assert.Equal(0x75c, t["time_scale_combat"].Offset);
        Assert.Equal(RuleType.Int, t["quirks_max_locked_positive"].Type);
        Assert.Equal(RuleType.Float, t["m_MaxForwardSpeed"].Type);
    }

    /// <summary>The generator found most of the loader's stores.</summary>
    [Fact]
    public void RuleTable_Size()
    {
        Assert.True(Addresses.RuleTable.Count >= 170, $"only {Addresses.RuleTable.Count} entries");
    }
}
