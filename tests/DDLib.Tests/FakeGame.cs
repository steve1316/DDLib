using System.Runtime.InteropServices;
using System.Text;
using DDLib.Game;

namespace DDLib.Tests;

/// <summary>A game API over fake memory: rule `f` (float 1.5) and `i` (int 3), and items provision (12) and supply/shovel (4).</summary>
public sealed unsafe class FakeGame : IDisposable
{
    /// <summary>The fake rules.</summary>
    private static readonly RuleEntry[] Table =
    [
        new("f", RuleType.Float, 0x10, 0, []),
        new("i", RuleType.Int, 0x20, 0, []),
    ];

    /// <summary>Every block to free.</summary>
    private readonly List<nint> _blocks = [];

    /// <summary>Stand-in for `_Rules`.</summary>
    public nint RulesMem { get; }

    /// <summary>True while the fake campaign is loaded.</summary>
    public bool InCampaign { get; set; } = true;

    /// <summary>The API, bound to the thread that made this.</summary>
    public GameApi Api { get; }

    /// <summary>Builds the fake memory and the API.</summary>
    public FakeGame()
    {
        RulesMem = Alloc(0x100);
        *(float*)(RulesMem + 0x10) = 1.5f;
        *(int*)(RulesMem + 0x20) = 3;
        var global = Alloc(8);
        *(nint*)global = MakeSystem(("provision", "", 12), ("supply", "shovel", 4));
        var values = new GameValues();
        var rules = new Rules(RulesMem, Table, new HashSet<string> { "f", "i" }, values, () => InCampaign);
        var items = new Items(global, true, values, () => InCampaign);
        Api = new GameApi(rules, items, new RosterSlots { Hooked = true }, values, Environment.CurrentManagedThreadId, () => InCampaign);
    }

    /// <summary>Frees every block.</summary>
    public void Dispose()
    {
        foreach (var b in _blocks) NativeMemory.Free((void*)b);
    }

    /// <summary>Allocates zeroed memory that `Dispose` frees.</summary>
    /// <param name="size">Bytes.</param>
    /// <returns>The block.</returns>
    private nint Alloc(int size)
    {
        var p = (nint)NativeMemory.AllocZeroed((nuint)size);
        _blocks.Add(p);
        return p;
    }

    /// <summary>Builds an inventory system whose vector holds stackable items.</summary>
    /// <param name="items">Type, id and limit of each item.</param>
    /// <returns>Address of the system.</returns>
    private nint MakeSystem(params (string Type, string Id, int Limit)[] items)
    {
        var list = Alloc(items.Length * 8);
        for (var i = 0; i < items.Length; i++)
        {
            var it = Alloc(0x160);
            Encoding.ASCII.GetBytes(items[i].Type).CopyTo(new Span<byte>((void*)it, 0x40));
            Encoding.ASCII.GetBytes(items[i].Id).CopyTo(new Span<byte>((void*)(it + 0x44), 0x40));
            *(int*)(it + 0x88) = items[i].Limit;
            *(byte*)(it + 0x99) = 1;
            ((nint*)list)[i] = it;
        }
        var sys = Alloc(0x30);
        ((nint*)sys)[0] = list;
        ((nint*)sys)[1] = list + items.Length * 8;
        ((nint*)sys)[2] = list + items.Length * 8;
        return sys;
    }
}
