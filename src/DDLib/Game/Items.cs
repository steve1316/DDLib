using System.Text;

namespace DDLib.Game;

/// <summary>Reads and writes item base stack limits. The game rebuilds its items on each campaign load, so every call walks the live list again.</summary>
/// <param name="systemGlobal">Address of the global that points at `Inventory::SystemClass`.</param>
/// <param name="on">True if the game's code matched what DDLib expects. If false, nothing is read.</param>
/// <param name="values">Store that does the writes.</param>
/// <param name="inCampaign">True while a campaign is loaded.</param>
public sealed unsafe class Items(nint systemGlobal, bool on, GameValues values, Func<bool> inCampaign)
{
    /// <summary>Lowest stack limit a mod may set.</summary>
    public const int MinLimit = 1;

    /// <summary>Highest stack limit a mod may set.</summary>
    public const int MaxLimit = 1_000_000;

    /// <summary>More items than this means the list is not what DDLib expects, so it reads as empty.</summary>
    private const int MaxItems = 4096;

    /// <summary>True if the game's code matched.</summary>
    public bool On => on;

    /// <summary>Every item pointer in the game's list now. Empty if there is no system or the list looks wrong.</summary>
    /// <returns>The pointers, skipping nulls.</returns>
    private List<nint> Live()
    {
        var sys = *(nint*)systemGlobal;
        if (sys == 0) return [];
        var begin = ((nint*)sys)[0];
        var end = ((nint*)sys)[1];
        var bytes = (long)end - begin;
        if (begin == 0 || bytes < 0 || bytes % 8 != 0 || bytes / 8 > MaxItems) return [];
        var list = new List<nint>((int)(bytes / 8));
        for (var p = begin; p < end; p += 8)
        {
            var item = *(nint*)p;
            if (item != 0) list.Add(item);
        }
        return list;
    }

    /// <summary>Reads a null-terminated name from a fixed buffer.</summary>
    /// <param name="p">Start of the buffer.</param>
    /// <returns>The name.</returns>
    private static string Name(nint p)
    {
        var span = new ReadOnlySpan<byte>((void*)p, Addresses.ItemNameLength);
        var n = span.IndexOf((byte)0);
        return Encoding.ASCII.GetString(n < 0 ? span : span[..n]);
    }

    /// <summary>True if the game lets this item's stack limit change. Trinkets say no.</summary>
    /// <param name="item">Item pointer.</param>
    /// <returns>The flag.</returns>
    private static bool CanModify(nint item) => *(byte*)(item + Addresses.ItemCanModifyOffset) != 0;

    /// <summary>True if the item is still in the live list with the same type and id, so writing to it is safe.</summary>
    /// <param name="item">Item pointer from an earlier lookup.</param>
    /// <param name="type">Its type then.</param>
    /// <param name="id">Its id then.</param>
    /// <returns>The answer.</returns>
    private bool IsStill(nint item, string type, string id) =>
        Live().Contains(item) && Name(item + Addresses.ItemTypeOffset) == type && Name(item + Addresses.ItemIdOffset) == id;

    /// <summary>Finds every copy of a stackable item and checks it can be used now.</summary>
    /// <remarks>The game keeps one copy per file that defines the item, like `base.supply` and `mode.supply`. Its own lookup takes the first one.</remarks>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <param name="items">The copies in list order, when the result is `Ok`.</param>
    /// <returns>`Off`, `NoCampaign`, `Unknown` or `Ok`.</returns>
    private ValueStatus Find(string type, string id, out List<nint> items)
    {
        items = [];
        if (!on) return ValueStatus.Off;
        if (!inCampaign()) return ValueStatus.NoCampaign;
        items = [.. Live().Where(p => CanModify(p) && Name(p + Addresses.ItemTypeOffset) == type && Name(p + Addresses.ItemIdOffset) == id)];
        return items.Count > 0 ? ValueStatus.Ok : ValueStatus.Unknown;
    }

    /// <summary>Lists every stackable item once. Trinkets are left out. A duplicated item shows its first copy, the one the game uses.</summary>
    /// <returns>Type, id and base stack limit of each. Empty when off or before a campaign.</returns>
    public IReadOnlyList<(string Type, string Id, int Limit)> List()
    {
        if (!on || !inCampaign()) return [];
        return [.. Live().Where(CanModify)
            .Select(p => (Type: Name(p + Addresses.ItemTypeOffset), Id: Name(p + Addresses.ItemIdOffset), Limit: *(int*)(p + Addresses.ItemStackLimitOffset)))
            .DistinctBy(i => (i.Type, i.Id))];
    }

    /// <summary>Reads an item's base stack limit.</summary>
    /// <param name="type">Item type, like `supply`.</param>
    /// <param name="id">Item id, like `shovel`, or empty.</param>
    /// <param name="limit">The limit.</param>
    /// <returns>`Ok`, or why it could not read.</returns>
    public ValueStatus TryGet(string type, string id, out int limit)
    {
        limit = 0;
        var status = Find(type, id, out var items);
        if (status == ValueStatus.Ok) limit = *(int*)(items[0] + Addresses.ItemStackLimitOffset);
        return status;
    }

    /// <summary>Writes an item's base stack limit to every copy. Extra limits the game adds on top stay the game's.</summary>
    /// <param name="mod">Mod handle of the writer.</param>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <param name="limit">New limit, from `MinLimit` to `MaxLimit`.</param>
    /// <returns>`Ok`, or why nothing was written.</returns>
    public ValueStatus Set(nint mod, string type, string id, int limit)
    {
        var status = Find(type, id, out var items);
        if (status != ValueStatus.Ok) return status;
        if (limit is < MinLimit or > MaxLimit) return ValueStatus.BadValue;
        foreach (var item in items) values.Write(mod, $"{type}/{id}", item + Addresses.ItemStackLimitOffset, BitConverter.GetBytes(limit), () => IsStill(item, type, id));
        return ValueStatus.Ok;
    }

    /// <summary>Puts the game's limit back on every copy. `Ok` even when it was never changed.</summary>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <returns>`Ok`, or why it could not reset.</returns>
    public ValueStatus Reset(string type, string id)
    {
        var status = Find(type, id, out var items);
        if (status == ValueStatus.Ok) foreach (var item in items) values.Reset(item + Addresses.ItemStackLimitOffset);
        return status;
    }

    /// <summary>Makes the items reader for the running game.</summary>
    /// <param name="img">The game image.</param>
    /// <param name="values">Store that does the writes.</param>
    /// <param name="inCampaign">True while a campaign is loaded.</param>
    /// <returns>The reader. It is off if the build is unknown or any checked bytes differ.</returns>
    public static Items Create(GameImage img, GameValues values, Func<bool> inCampaign) => Create(img, img.Base + Addresses.InventorySystemRva, values, inCampaign);

    /// <summary>Makes an items reader over any image. Checks every pinned code spot and logs each mismatch.</summary>
    /// <param name="img">The image holding the checked code.</param>
    /// <param name="systemGlobal">Address of the system pointer global.</param>
    /// <param name="values">Store that does the writes.</param>
    /// <param name="inCampaign">True while a campaign is loaded.</param>
    /// <returns>The reader.</returns>
    public static Items Create(GameImage img, nint systemGlobal, GameValues values, Func<bool> inCampaign)
    {
        var on = img.IsKnownBuild;
        foreach (var (rva, bytes) in Addresses.ItemChecks)
        {
            if (!on || img.Matches(rva, bytes)) continue;
            Log.Warn($"items off: code at RVA 0x{rva:x} is not what DDLib expects");
            on = false;
        }
        Log.Info(on ? "items on" : "items off");
        return new Items(systemGlobal, on, values, inCampaign);
    }
}
