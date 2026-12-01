using System.Runtime.InteropServices;
using System.Text;
using DDLib.Game;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for item stack limits over a fake inventory system laid out like the game's.</summary>
public sealed unsafe class ItemsTests : IDisposable
{
    /// <summary>Size of one fake item object.</summary>
    private const int ItemSize = 0x160;

    /// <summary>The global that points at the system.</summary>
    private readonly nint* _global = (nint*)NativeMemory.AllocZeroed(8);

    /// <summary>Fake systems. The second one stands for the list after a reload.</summary>
    private readonly List<nint> _blocks = [];

    /// <summary>Mod handle for writes.</summary>
    private readonly nint _mod = ModRegistry.Add("itemstest");

    /// <summary>True while the fake campaign is loaded.</summary>
    private bool _inCampaign = true;

    /// <summary>Points the global at a list of provision (12), shovel (4) and one trinket.</summary>
    public ItemsTests() => *_global = MakeSystem(("provision", "", 12, true), ("supply", "shovel", 4, true), ("trinket", "sun_ring", 1, false));

    /// <summary>Frees every fake block.</summary>
    public void Dispose()
    {
        foreach (var b in _blocks) NativeMemory.Free((void*)b);
        NativeMemory.Free(_global);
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

    /// <summary>Builds a system whose vector holds the given items.</summary>
    /// <param name="items">Type, id, limit and the can-modify flag of each item.</param>
    /// <returns>Address of the system.</returns>
    private nint MakeSystem(params (string Type, string Id, int Limit, bool CanModify)[] items)
    {
        var list = Alloc(items.Length * 8);
        for (var i = 0; i < items.Length; i++)
        {
            var it = Alloc(ItemSize);
            Encoding.ASCII.GetBytes(items[i].Type).CopyTo(new Span<byte>((void*)it, 0x40));
            Encoding.ASCII.GetBytes(items[i].Id).CopyTo(new Span<byte>((void*)(it + 0x44), 0x40));
            *(int*)(it + 0x88) = items[i].Limit;
            *(byte*)(it + 0x99) = (byte)(items[i].CanModify ? 1 : 0);
            ((nint*)list)[i] = it;
        }
        var sys = Alloc(0x30);
        ((nint*)sys)[0] = list;
        ((nint*)sys)[1] = list + items.Length * 8;
        ((nint*)sys)[2] = list + items.Length * 8;
        return sys;
    }

    /// <summary>The item pointer at an index of the current list.</summary>
    /// <param name="i">Index.</param>
    /// <returns>The item.</returns>
    private nint Item(int i) => ((nint*)*(nint*)*_global)[i];

    /// <summary>Makes the items reader.</summary>
    /// <param name="values">Store, or a new one.</param>
    /// <returns>The reader.</returns>
    private Items Make(GameValues? values = null) => new((nint)_global, true, values ?? new GameValues(), () => _inCampaign);

    /// <summary>The list has every stackable item and leaves out trinkets.</summary>
    [Fact]
    public void List_ReadsAllItems_SkipsTrinkets()
    {
        Assert.Equal([("provision", "", 12), ("supply", "shovel", 4)], Make().List());
    }

    /// <summary>An item is found by type and id.</summary>
    [Fact]
    public void TryGet_ByTypeAndId()
    {
        Assert.Equal(ValueStatus.Ok, Make().TryGet("supply", "shovel", out var limit));
        Assert.Equal(4, limit);
    }

    /// <summary>Items with no id use an empty id.</summary>
    [Fact]
    public void TryGet_EmptyId()
    {
        Assert.Equal(ValueStatus.Ok, Make().TryGet("provision", "", out var limit));
        Assert.Equal(12, limit);
    }

    /// <summary>Trinkets act as unknown.</summary>
    [Fact]
    public void Trinket_IsUnknown()
    {
        Assert.Equal(ValueStatus.Unknown, Make().Set(_mod, "trinket", "sun_ring", 5));
        Assert.Equal(1, *(int*)(Item(2) + 0x88));
    }

    /// <summary>Limits below 1 are refused.</summary>
    [Fact]
    public void Set_Zero_IsBadValue()
    {
        Assert.Equal(ValueStatus.BadValue, Make().Set(_mod, "provision", "", 0));
    }

    /// <summary>Limits above 1,000,000 are refused.</summary>
    [Fact]
    public void Set_TooBig_IsBadValue()
    {
        Assert.Equal(ValueStatus.BadValue, Make().Set(_mod, "provision", "", 1_000_001));
        Assert.Equal(ValueStatus.Ok, Make().Set(_mod, "provision", "", 1_000_000));
    }

    /// <summary>Reset puts the loaded limit back.</summary>
    [Fact]
    public void Set_ThenReset_RestoresOriginal()
    {
        var items = Make();
        Assert.Equal(ValueStatus.Ok, items.Set(_mod, "provision", "", 24));
        Assert.Equal(24, *(int*)(Item(0) + 0x88));
        Assert.Equal(ValueStatus.Ok, items.Reset("provision", ""));
        Assert.Equal(12, *(int*)(Item(0) + 0x88));
    }

    /// <summary>Before a campaign loads, nothing is read or written.</summary>
    [Fact]
    public void Set_NoCampaign_ReturnsNoCampaign()
    {
        _inCampaign = false;
        Assert.Equal(ValueStatus.NoCampaign, Make().Set(_mod, "provision", "", 24));
        Assert.Equal(ValueStatus.NoCampaign, Make().TryGet("provision", "", out _));
        Assert.Empty(Make().List());
        Assert.Equal(12, *(int*)(Item(0) + 0x88));
    }

    /// <summary>An item not in the list is unknown.</summary>
    [Fact]
    public void Unknown_Item_IsUnknown()
    {
        Assert.Equal(ValueStatus.Unknown, Make().TryGet("supply", "nope", out _));
    }

    /// <summary>A reader whose bytes did not match does nothing.</summary>
    [Fact]
    public void Off_ReturnsOff()
    {
        var items = new Items((nint)_global, false, new GameValues(), () => true);
        Assert.Equal(ValueStatus.Off, items.TryGet("provision", "", out _));
        Assert.Empty(items.List());
    }

    /// <summary>A null system pointer reads as an empty list.</summary>
    [Fact]
    public void NoSystem_IsEmpty()
    {
        *_global = 0;
        Assert.Empty(Make().List());
        Assert.Equal(ValueStatus.Unknown, Make().TryGet("provision", "", out _));
    }

    /// <summary>After the game rebuilds its list, the next call finds the new item.</summary>
    [Fact]
    public void Lookup_AfterContainerMoves_UsesNewAddress()
    {
        var items = Make();
        var old = Item(0);
        Assert.Equal(ValueStatus.Ok, items.TryGet("provision", "", out _));
        *_global = MakeSystem(("provision", "", 12, true));
        Assert.Equal(ValueStatus.Ok, items.Set(_mod, "provision", "", 30));
        Assert.Equal(30, *(int*)(Item(0) + 0x88));
        Assert.Equal(12, *(int*)(old + 0x88));
    }

    /// <summary>Restore skips an item that left the list, and still restores the rest.</summary>
    [Fact]
    public void RestoreAll_SkipsItemsNoLongerListed()
    {
        var values = new GameValues();
        var items = Make(values);
        items.Set(_mod, "provision", "", 30);
        var old = Item(0);
        *_global = MakeSystem(("provision", "", 12, true));
        *(int*)(old + 0x88) = 99;
        Assert.Equal(0, values.RestoreAll());
        Assert.Equal(99, *(int*)(old + 0x88));
        Assert.Equal(0, values.Count);
    }

    /// <summary>Restore skips an address the game reused for a different item.</summary>
    [Fact]
    public void RestoreAll_SkipsReusedAddress()
    {
        var values = new GameValues();
        Make(values).Set(_mod, "provision", "", 30);
        Encoding.ASCII.GetBytes("gold\0").CopyTo(new Span<byte>((void*)Item(0), 5));
        Assert.Equal(0, values.RestoreAll());
        Assert.Equal(30, *(int*)(Item(0) + 0x88));
    }

    /// <summary>The game keeps a copy of an item for each file that defines it. The list shows the first, like the game's own lookup.</summary>
    [Fact]
    public void List_Duplicate_ShowsFirstOnly()
    {
        *_global = MakeSystem(("provision", "", 12, true), ("supply", "shovel", 4, true), ("provision", "", 8, true));
        Assert.Equal([("provision", "", 12), ("supply", "shovel", 4)], Make().List());
        Assert.Equal(ValueStatus.Ok, Make().TryGet("provision", "", out var limit));
        Assert.Equal(12, limit);
    }

    /// <summary>A write and a reset reach every copy of a duplicated item.</summary>
    [Fact]
    public void Set_Duplicate_WritesEveryCopy()
    {
        *_global = MakeSystem(("provision", "", 12, true), ("provision", "", 8, true));
        var values = new GameValues();
        var items = Make(values);

        Assert.Equal(ValueStatus.Ok, items.Set(_mod, "provision", "", 24));
        Assert.Equal((24, 24), (*(int*)(Item(0) + 0x88), *(int*)(Item(1) + 0x88)));
        Assert.Equal(ValueStatus.Ok, items.Reset("provision", ""));
        Assert.Equal((12, 8), (*(int*)(Item(0) + 0x88), *(int*)(Item(1) + 0x88)));
        items.Set(_mod, "provision", "", 24);
        Assert.Equal(2, values.RestoreAll());
        Assert.Equal((12, 8), (*(int*)(Item(0) + 0x88), *(int*)(Item(1) + 0x88)));
    }

    /// <summary>Changed game code turns items off.</summary>
    [Fact]
    public void Create_BadBytes_IsOff()
    {
        var size = Addresses.ItemChecks.Max(c => c.Rva + c.Bytes.Length);
        var img = Alloc(size);
        foreach (var (rva, bytes) in Addresses.ItemChecks) bytes.CopyTo(new Span<byte>((void*)(img + rva), bytes.Length));
        Assert.True(Items.Create(new GameImage(img, Addresses.GameTimestamp), (nint)_global, new GameValues(), () => true).On);
        *(byte*)(img + Addresses.ItemChecks[^1].Rva) = 0xCC;
        Assert.False(Items.Create(new GameImage(img, Addresses.GameTimestamp), (nint)_global, new GameValues(), () => true).On);
    }
}
