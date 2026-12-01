using System.Runtime.InteropServices;
using DDLib.Game;

namespace DDLib.Mods;

/// <summary>Names of loaded mods. A mod handle is its 1-based index here.</summary>
public static class ModRegistry
{
    /// <summary>Guards `Names`.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Mod names in load order.</summary>
    private static readonly List<string> Names = [];

    /// <summary>Adds a mod.</summary>
    /// <param name="name">Mod name, used as its log tag.</param>
    /// <returns>Its handle, starting at 1.</returns>
    public static nint Add(string name)
    {
        lock (Gate)
        {
            Names.Add(name);
            return Names.Count;
        }
    }

    /// <summary>Tells if a handle belongs to a mod.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <returns>True if known.</returns>
    public static bool Has(nint mod)
    {
        lock (Gate) return mod >= 1 && mod <= Names.Count;
    }

    /// <summary>Gets a mod's name.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <returns>The name, or `unknown mod`.</returns>
    public static string Name(nint mod)
    {
        lock (Gate) return mod >= 1 && mod <= Names.Count ? Names[(int)mod - 1] : "unknown mod";
    }
}

/// <summary>The function table a mod gets in `ddlib_mod_init`. Fields are only ever added at the end. v2 added the game values.</summary>
/// <remarks>Every v2 function returns a `ValueStatus`. Strings are null-terminated UTF-8.</remarks>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct DDLibHost
{
    /// <summary>Size of this struct in bytes.</summary>
    public uint Size;

    /// <summary>ABI version. 2 now.</summary>
    public uint Version;

    /// <summary>`log(mod, level, utf8)`. Level 0 info, 1 warn, 2 error.</summary>
    public delegate* unmanaged<nint, int, byte*, void> Log;

    /// <summary>`subscribe(mod, event_id, cb, user)`. Returns 0, or -1 for bad args. `cb(event_id, data, user)` gets `data` pointing to `{int from; int to;}`.</summary>
    public delegate* unmanaged<nint, int, nint, nint, int> Subscribe;

    /// <summary>`get_state()`. The current app state, or -1 if the state hook is off.</summary>
    public delegate* unmanaged<int> GetState;

    /// <summary>v2. `rule_count()`. How many rule keys are on, or 0 when the game API is off.</summary>
    public delegate* unmanaged<int> RuleCount;

    /// <summary>v2. `rule_info(index, key, type)`. Gives a rule's key and `RuleType`. The key string lives forever.</summary>
    public delegate* unmanaged<int, byte**, int*, int> RuleInfo;

    /// <summary>v2. `rule_get(key, value)`. Reads a rule as a double.</summary>
    public delegate* unmanaged<byte*, double*, int> RuleGet;

    /// <summary>v2. `rule_set(mod, key, value)`. Writes a rule. Ints round and bools take 0 or 1.</summary>
    public delegate* unmanaged<nint, byte*, double, int> RuleSet;

    /// <summary>v2. `rule_reset(mod, key)`. Puts the game's value back.</summary>
    public delegate* unmanaged<nint, byte*, int> RuleReset;

    /// <summary>v2. `item_list(buf, cap)`. Writes `type\tid\tlimit\n` lines and returns the bytes needed, or a negative `ValueStatus`. Writes nothing if `cap` is too small.</summary>
    public delegate* unmanaged<byte*, int, int> ItemList;

    /// <summary>v2. `item_get(type, id, limit)`. Reads an item's base stack limit.</summary>
    public delegate* unmanaged<byte*, byte*, int*, int> ItemGet;

    /// <summary>v2. `item_set(mod, type, id, limit)`. Writes an item's base stack limit.</summary>
    public delegate* unmanaged<nint, byte*, byte*, int, int> ItemSet;

    /// <summary>v2. `item_reset(mod, type, id)`. Puts the game's limit back.</summary>
    public delegate* unmanaged<nint, byte*, byte*, int> ItemReset;

    /// <summary>v2. `roster_set_bonus(mod, bonus)`. Adds slots to the roster cap. 0 clears it.</summary>
    public delegate* unmanaged<nint, int, int> RosterSetBonus;

    /// <summary>v2. `roster_set_cap(mod, cap)`. Fixes the roster cap. The highest mod cap wins. 0 or less clears it.</summary>
    public delegate* unmanaged<nint, int, int> RosterSetCap;

    /// <summary>v2. `roster_get(game, result)`. The game's cap and DDLib's cap from the last time the game asked.</summary>
    public delegate* unmanaged<uint*, uint*, int> RosterGet;
}

/// <summary>Builds the host table and implements its functions.</summary>
public static unsafe class HostApi
{
    /// <summary>ABI version we give mods.</summary>
    public const uint Version = 2;

    /// <summary>Bus that `subscribe` adds to.</summary>
    private static EventBus? s_bus;

    /// <summary>Source for `get_state`.</summary>
    private static Func<int>? s_getState;

    /// <summary>Game API for the v2 calls, or null when it is off.</summary>
    private static GameApi? s_api;

    /// <summary>UTF-8 copies of the rule keys for `rule_info`. Never freed, since mods may keep them.</summary>
    private static nint[] s_keys = [];

    /// <summary>Calls a native event callback.</summary>
    /// <param name="cb">The `cb(event_id, data, user)` pointer.</param>
    /// <param name="user">Value the mod passed to `subscribe`.</param>
    private sealed class NativeHandler(nint cb, nint user)
    {
        /// <summary>Calls the callback with `{from, to}` on the stack.</summary>
        /// <param name="e">The event.</param>
        public void Invoke(GameEvent e)
        {
            var pair = stackalloc int[2] { (int)e.From, (int)e.To };
            ((delegate* unmanaged<int, nint, nint, void>)cb)((int)e.Id, (nint)pair, user);
        }
    }

    /// <summary>Makes the host table. It is never freed, since mods keep the pointer.</summary>
    /// <param name="bus">Bus for `subscribe`.</param>
    /// <param name="getState">Source for `get_state`. Returns -1 while the hook is off.</param>
    /// <param name="api">Game API for the v2 calls. Null turns them off.</param>
    /// <returns>The table.</returns>
    public static DDLibHost* Create(EventBus bus, Func<int> getState, GameApi? api = null)
    {
        s_bus = bus;
        s_getState = getState;
        s_api = api;
        s_keys = api == null ? [] : [.. api.Rules.Keys.Select(e => Marshal.StringToCoTaskMemUTF8(e.Key))];
        var host = (DDLibHost*)NativeMemory.AllocZeroed((nuint)sizeof(DDLibHost));
        host->Size = (uint)sizeof(DDLibHost);
        host->Version = Version;
        host->Log = &HostLog;
        host->Subscribe = &HostSubscribe;
        host->GetState = &HostGetState;
        host->RuleCount = &RuleCount;
        host->RuleInfo = &RuleInfo;
        host->RuleGet = &RuleGet;
        host->RuleSet = &RuleSet;
        host->RuleReset = &RuleReset;
        host->ItemList = &ItemList;
        host->ItemGet = &ItemGet;
        host->ItemSet = &ItemSet;
        host->ItemReset = &ItemReset;
        host->RosterSetBonus = &RosterSetBonus;
        host->RosterSetCap = &RosterSetCap;
        host->RosterGet = &RosterGet;
        return host;
    }

    /// <summary>Checks a v2 call may run: the mod is known, the game API is on and this is the game thread.</summary>
    /// <param name="mod">Mod handle, or null for calls that take none.</param>
    /// <param name="api">The game API when the result is `Ok`.</param>
    /// <returns>`Unknown`, `Off`, `WrongThread` or `Ok`.</returns>
    private static ValueStatus Gate(nint? mod, out GameApi api)
    {
        api = s_api!;
        if (mod is { } m && !ModRegistry.Has(m)) return ValueStatus.Unknown;
        if (api == null) return ValueStatus.Off;
        return api.OnGameThread ? ValueStatus.Ok : ValueStatus.WrongThread;
    }

    /// <summary>Reads a string argument.</summary>
    /// <param name="p">Null-terminated UTF-8, or null.</param>
    /// <returns>The string, or null.</returns>
    private static string? Str(byte* p) => p == null ? null : Marshal.PtrToStringUTF8((nint)p);

    /// <summary>Logs an exception that reached an entry point. Never throws.</summary>
    /// <param name="what">The entry point.</param>
    /// <param name="ex">The exception.</param>
    /// <returns>`Off`, as an int.</returns>
    private static int Thrown(string what, Exception ex)
    {
        try
        {
            Log.Error($"{what} threw {ex}");
        }
        catch
        {
        }
        return (int)ValueStatus.Off;
    }

    /// <summary>`log` entry point.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="level">0 info, 1 warn, 2 error.</param>
    /// <param name="utf8">Null-terminated text. Null is ignored.</param>
    [UnmanagedCallersOnly]
    private static void HostLog(nint mod, int level, byte* utf8)
    {
        try
        {
            if (utf8 != null) Log.Write(ModRegistry.Name(mod), level, Marshal.PtrToStringUTF8((nint)utf8) ?? "");
        }
        catch
        {
        }
    }

    /// <summary>`subscribe` entry point.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="id">Event id.</param>
    /// <param name="cb">Native callback.</param>
    /// <param name="user">Passed back to the callback.</param>
    /// <returns>0, or -1 for bad args.</returns>
    [UnmanagedCallersOnly]
    private static int HostSubscribe(nint mod, int id, nint cb, nint user)
    {
        try
        {
            var bus = s_bus;
            if (bus == null || cb == 0 || !Enum.IsDefined((GameEventId)id) || !ModRegistry.Has(mod)) return -1;
            bus.Subscribe(mod, (GameEventId)id, new NativeHandler(cb, user).Invoke);
            return 0;
        }
        catch
        {
            return -1;
        }
    }

    /// <summary>`get_state` entry point.</summary>
    /// <returns>The app state, or -1.</returns>
    [UnmanagedCallersOnly]
    private static int HostGetState()
    {
        try
        {
            return s_getState?.Invoke() ?? -1;
        }
        catch
        {
            return -1;
        }
    }

    // ////////////////////////////////////////////////////////////////////////////////////////////////////
    // ////////////////////////////////////////////////////////////////////////////////////////////////////
    // v2: rules

    /// <summary>`rule_count` entry point. The keys never change, so any thread may call it.</summary>
    /// <returns>How many keys are on.</returns>
    [UnmanagedCallersOnly]
    private static int RuleCount()
    {
        try
        {
            return s_keys.Length;
        }
        catch (Exception ex)
        {
            return Thrown("rule_count", ex);
        }
    }

    /// <summary>`rule_info` entry point. The keys never change, so any thread may call it.</summary>
    /// <param name="index">Key index, from 0.</param>
    /// <param name="key">Gets the key string.</param>
    /// <param name="type">Gets the `RuleType`.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int RuleInfo(int index, byte** key, int* type)
    {
        try
        {
            if (s_api == null) return (int)ValueStatus.Off;
            if (key == null || type == null) return (int)ValueStatus.BadValue;
            if (index < 0 || index >= s_keys.Length) return (int)ValueStatus.Unknown;
            *key = (byte*)s_keys[index];
            *type = (int)s_api.Rules.Keys[index].Type;
            return (int)ValueStatus.Ok;
        }
        catch (Exception ex)
        {
            return Thrown("rule_info", ex);
        }
    }

    /// <summary>`rule_get` entry point.</summary>
    /// <param name="key">Rule key.</param>
    /// <param name="value">Gets the value.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int RuleGet(byte* key, double* value)
    {
        try
        {
            var status = Gate(null, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            if (Str(key) is not { } k || value == null) return (int)ValueStatus.BadValue;
            status = api.Rules.TryGet(k, out var v);
            if (status == ValueStatus.Ok) *value = v;
            return (int)status;
        }
        catch (Exception ex)
        {
            return Thrown("rule_get", ex);
        }
    }

    /// <summary>`rule_set` entry point.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="key">Rule key.</param>
    /// <param name="value">New value.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int RuleSet(nint mod, byte* key, double value)
    {
        try
        {
            var status = Gate(mod, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            return (int)(Str(key) is { } k ? api.Rules.Set(mod, k, value) : ValueStatus.BadValue);
        }
        catch (Exception ex)
        {
            return Thrown("rule_set", ex);
        }
    }

    /// <summary>`rule_reset` entry point.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="key">Rule key.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int RuleReset(nint mod, byte* key)
    {
        try
        {
            var status = Gate(mod, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            return (int)(Str(key) is { } k ? api.Rules.Reset(k) : ValueStatus.BadValue);
        }
        catch (Exception ex)
        {
            return Thrown("rule_reset", ex);
        }
    }

    // ////////////////////////////////////////////////////////////////////////////////////////////////////
    // ////////////////////////////////////////////////////////////////////////////////////////////////////
    // v2: items

    /// <summary>`item_list` entry point.</summary>
    /// <param name="buf">Buffer for the lines, or null to ask the size.</param>
    /// <param name="cap">Buffer size in bytes.</param>
    /// <returns>Bytes needed, or a negative `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int ItemList(byte* buf, int cap)
    {
        try
        {
            var status = Gate(null, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            if (!api.Items.On) return (int)ValueStatus.Off;
            if (!api.InCampaign) return (int)ValueStatus.NoCampaign;
            var text = string.Concat(api.Items.List().Select(i => $"{i.Type}\t{i.Id}\t{i.Limit}\n"));
            var bytes = System.Text.Encoding.UTF8.GetBytes(text);
            if (buf != null && cap >= bytes.Length) bytes.CopyTo(new Span<byte>(buf, bytes.Length));
            return bytes.Length;
        }
        catch (Exception ex)
        {
            return Thrown("item_list", ex);
        }
    }

    /// <summary>`item_get` entry point.</summary>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <param name="limit">Gets the base stack limit.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int ItemGet(byte* type, byte* id, int* limit)
    {
        try
        {
            var status = Gate(null, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            if (Str(type) is not { } t || Str(id) is not { } i || limit == null) return (int)ValueStatus.BadValue;
            status = api.Items.TryGet(t, i, out var v);
            if (status == ValueStatus.Ok) *limit = v;
            return (int)status;
        }
        catch (Exception ex)
        {
            return Thrown("item_get", ex);
        }
    }

    /// <summary>`item_set` entry point.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <param name="limit">New base stack limit.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int ItemSet(nint mod, byte* type, byte* id, int limit)
    {
        try
        {
            var status = Gate(mod, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            return (int)(Str(type) is { } t && Str(id) is { } i ? api.Items.Set(mod, t, i, limit) : ValueStatus.BadValue);
        }
        catch (Exception ex)
        {
            return Thrown("item_set", ex);
        }
    }

    /// <summary>`item_reset` entry point.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="type">Item type.</param>
    /// <param name="id">Item id, or empty.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int ItemReset(nint mod, byte* type, byte* id)
    {
        try
        {
            var status = Gate(mod, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            return (int)(Str(type) is { } t && Str(id) is { } i ? api.Items.Reset(t, i) : ValueStatus.BadValue);
        }
        catch (Exception ex)
        {
            return Thrown("item_reset", ex);
        }
    }

    // ////////////////////////////////////////////////////////////////////////////////////////////////////
    // ////////////////////////////////////////////////////////////////////////////////////////////////////
    // v2: roster

    /// <summary>`roster_set_bonus` entry point. `Off` without the roster hook. Needs a loaded campaign, since closing it clears every slot.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="bonus">Slots to add.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int RosterSetBonus(nint mod, int bonus)
    {
        try
        {
            var status = Gate(mod, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            return (int)api.SetRosterBonus(mod, bonus);
        }
        catch (Exception ex)
        {
            return Thrown("roster_set_bonus", ex);
        }
    }

    /// <summary>`roster_set_cap` entry point. `Off` without the roster hook. Needs a loaded campaign, since closing it clears every slot.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="cap">The cap.</param>
    /// <returns>A `ValueStatus`.</returns>
    [UnmanagedCallersOnly]
    private static int RosterSetCap(nint mod, int cap)
    {
        try
        {
            var status = Gate(mod, out var api);
            if (status != ValueStatus.Ok) return (int)status;
            return (int)api.SetRosterCap(mod, cap);
        }
        catch (Exception ex)
        {
            return Thrown("roster_set_cap", ex);
        }
    }

    /// <summary>`roster_get` entry point.</summary>
    /// <param name="game">Gets the game's own cap.</param>
    /// <param name="result">Gets the cap DDLib gave the game.</param>
    /// <returns>A `ValueStatus`. `Off` while the roster hook is off.</returns>
    [UnmanagedCallersOnly]
    private static int RosterGet(uint* game, uint* result)
    {
        try
        {
            var status = Gate(null, out _);
            if (status != ValueStatus.Ok) return (int)status;
            if (!RosterHook.On) return (int)ValueStatus.Off;
            if (game == null || result == null) return (int)ValueStatus.BadValue;
            *game = RosterHook.LastGame;
            *result = RosterHook.LastResult;
            return (int)ValueStatus.Ok;
        }
        catch (Exception ex)
        {
            return Thrown("roster_get", ex);
        }
    }
}
