// DDLib mod SDK. Reference DDLib.Sdk from a NativeAOT mod project, then export `ddlib_mod_init` and return `DDLibMod.Start(host, mod, setup)` from it.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DDLib.Sdk;

/// <summary>Talks to DDLib. One per mod DLL.</summary>
public static unsafe class DDLibMod
{
    /// <summary>The host table, mod ABI v2. A v1 host's table ends after `GetState`.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Host
    {
        /// <summary>Size of the table.</summary>
        public uint Size;

        /// <summary>ABI version.</summary>
        public uint Version;

        /// <summary>`log(mod, level, utf8)`.</summary>
        public delegate* unmanaged<nint, int, byte*, void> Log;

        /// <summary>`subscribe(mod, event_id, cb, user)`.</summary>
        public delegate* unmanaged<nint, int, nint, nint, int> Subscribe;

        /// <summary>`get_state()`.</summary>
        public delegate* unmanaged<int> GetState;

        /// <summary>v2. `rule_count()`.</summary>
        public delegate* unmanaged<int> RuleCount;

        /// <summary>v2. `rule_info(index, key, type)`.</summary>
        public delegate* unmanaged<int, byte**, int*, int> RuleInfo;

        /// <summary>v2. `rule_get(key, value)`.</summary>
        public delegate* unmanaged<byte*, double*, int> RuleGet;

        /// <summary>v2. `rule_set(mod, key, value)`.</summary>
        public delegate* unmanaged<nint, byte*, double, int> RuleSet;

        /// <summary>v2. `rule_reset(mod, key)`.</summary>
        public delegate* unmanaged<nint, byte*, int> RuleReset;

        /// <summary>v2. `item_list(buf, cap)`.</summary>
        public delegate* unmanaged<byte*, int, int> ItemList;

        /// <summary>v2. `item_get(type, id, limit)`.</summary>
        public delegate* unmanaged<byte*, byte*, int*, int> ItemGet;

        /// <summary>v2. `item_set(mod, type, id, limit)`.</summary>
        public delegate* unmanaged<nint, byte*, byte*, int, int> ItemSet;

        /// <summary>v2. `item_reset(mod, type, id)`.</summary>
        public delegate* unmanaged<nint, byte*, byte*, int> ItemReset;

        /// <summary>v2. `roster_set_bonus(mod, bonus)`.</summary>
        public delegate* unmanaged<nint, int, int> RosterSetBonus;

        /// <summary>v2. `roster_set_cap(mod, cap)`.</summary>
        public delegate* unmanaged<nint, int, int> RosterSetCap;

        /// <summary>v2. `roster_get(game, result)`.</summary>
        public delegate* unmanaged<uint*, uint*, int> RosterGet;
    }

    /// <summary>Size of a v1 table: two uints and three pointers.</summary>
    private const int V1Size = 8 + 3 * 8;

    /// <summary>The host table, or null before `Init`.</summary>
    private static Host* s_host;

    /// <summary>Our mod handle.</summary>
    private static nint s_mod;

    /// <summary>Handlers. The index is the `user` value given to the host.</summary>
    private static readonly List<Action<GameEvent>> Handlers = [];

    /// <summary>True if the host has the v2 game value calls.</summary>
    private static bool V2 => s_host != null && s_host->Version >= 2 && s_host->Size >= sizeof(Host);

    /// <summary>Makes a null-terminated UTF-8 copy of a string for the host.</summary>
    /// <param name="s">The string.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

    /// <summary>Connects to DDLib. Call it first, from `ddlib_mod_init`.</summary>
    /// <param name="host">The `host` argument of `ddlib_mod_init`.</param>
    /// <param name="mod">The `mod` argument of `ddlib_mod_init`.</param>
    /// <returns>False if the host is missing or too old.</returns>
    public static bool Init(nint host, nint mod)
    {
        var h = (Host*)host;
        if (h == null || h->Version < 1 || h->Size < V1Size) return false;
        s_host = h;
        s_mod = mod;
        return true;
    }

    /// <summary>Connects to DDLib, then runs `setup`. If `setup` throws, the error is logged instead of crashing the game.</summary>
    /// <param name="host">The `host` argument of `ddlib_mod_init`.</param>
    /// <param name="mod">The `mod` argument of `ddlib_mod_init`.</param>
    /// <param name="setup">Subscribes handlers and does any other setup. Returns false to fail.</param>
    /// <returns>0 on success, or 1 on failure. Return it straight from `ddlib_mod_init`.</returns>
    public static int Start(nint host, nint mod, Func<bool> setup)
    {
        try
        {
            return Init(host, mod) && setup() ? 0 : 1;
        }
        catch (Exception ex)
        {
            LogThrown("setup", ex);
            return 1;
        }
    }

    /// <summary>Logs an exception as an error. Never throws, so it is safe inside a catch.</summary>
    /// <param name="what">What threw, for the log.</param>
    /// <param name="ex">The exception.</param>
    private static void LogThrown(string what, Exception ex)
    {
        try
        {
            Log($"{what} threw {ex.GetType().Name}: {ex.Message}", 2);
        }
        catch
        {
        }
    }

    /// <summary>Writes a line to `ddlib.log`, tagged with this mod's name.</summary>
    /// <param name="msg">The message.</param>
    /// <param name="level">0 info, 1 warn, 2 error.</param>
    public static void Log(string msg, int level = 0)
    {
        if (s_host == null) return;
        var bytes = Utf8(msg);
        fixed (byte* p = bytes) s_host->Log(s_mod, level, p);
    }

    /// <summary>Runs `handler` on the game thread each time the event fires. If it throws, the error is logged.</summary>
    /// <param name="id">Event to handle.</param>
    /// <param name="handler">What to run.</param>
    /// <returns>False before `Init` or if the host refused.</returns>
    public static bool On(GameEventId id, Action<GameEvent> handler)
    {
        if (s_host == null) return false;
        Handlers.Add(handler);
        if (s_host->Subscribe(s_mod, (int)id, (nint)(delegate* unmanaged<int, nint, nint, void>)&Dispatch, Handlers.Count - 1) == 0) return true;
        Handlers.RemoveAt(Handlers.Count - 1);
        return false;
    }

    /// <summary>The native callback the host calls. Never lets an exception out.</summary>
    /// <param name="id">Event id.</param>
    /// <param name="data">Points to `{from, to}`, or null.</param>
    /// <param name="user">Handler index.</param>
    [UnmanagedCallersOnly]
    private static void Dispatch(int id, nint data, nint user)
    {
        try
        {
            var pair = (int*)data;
            var e = pair == null ? new GameEvent((GameEventId)id, 0, 0) : new GameEvent((GameEventId)id, (AppState)pair[0], (AppState)pair[1]);
            Handlers[(int)user](e);
        }
        catch (Exception ex)
        {
            LogThrown($"{(GameEventId)id} handler", ex);
        }
    }

    /// <summary>Game rules from `_Rules`, by the key name in the game's rules files. Writes need a loaded campaign and are undone when it closes.</summary>
    public static class Rules
    {
        /// <summary>Every rule key DDLib can read and write, sorted. Empty on a v1 host.</summary>
        public static IReadOnlyList<(string Key, RuleType Type)> Keys
        {
            get
            {
                if (!V2) return [];
                var n = s_host->RuleCount();
                var list = new List<(string, RuleType)>(n);
                for (var i = 0; i < n; i++)
                {
                    byte* key;
                    int type;
                    if (s_host->RuleInfo(i, &key, &type) == 0) list.Add((Marshal.PtrToStringUTF8((nint)key) ?? "", (RuleType)type));
                }
                return list;
            }
        }

        /// <summary>Reads a rule. Ints and bools come back as whole numbers.</summary>
        /// <param name="key">Rule key, like `time_scale_combat`.</param>
        /// <param name="value">The value.</param>
        /// <returns>`Ok`, or why it could not read.</returns>
        public static ValueStatus TryGet(string key, out double value)
        {
            value = 0;
            if (!V2) return ValueStatus.Off;
            double v;
            ValueStatus status;
            fixed (byte* k = Utf8(key)) status = (ValueStatus)s_host->RuleGet(k, &v);
            if (status == ValueStatus.Ok) value = v;
            return status;
        }

        /// <summary>Writes a rule. Ints round to the nearest whole number and bools take 0 or 1.</summary>
        /// <param name="key">Rule key.</param>
        /// <param name="value">New value.</param>
        /// <returns>`Ok`, or why nothing was written.</returns>
        public static ValueStatus Set(string key, double value)
        {
            if (!V2) return ValueStatus.Off;
            fixed (byte* k = Utf8(key)) return (ValueStatus)s_host->RuleSet(s_mod, k, value);
        }

        /// <summary>Puts the game's value back.</summary>
        /// <param name="key">Rule key.</param>
        /// <returns>`Ok`, or why it could not reset.</returns>
        public static ValueStatus Reset(string key)
        {
            if (!V2) return ValueStatus.Off;
            fixed (byte* k = Utf8(key)) return (ValueStatus)s_host->RuleReset(s_mod, k);
        }
    }

    /// <summary>Base stack limits of items, by type and id as in the game's inventory files. Trinkets are left out.</summary>
    public static class Items
    {
        /// <summary>Lists every stackable item. Empty on a v1 host or before a campaign loads.</summary>
        /// <returns>Type, id and base stack limit of each.</returns>
        public static IReadOnlyList<(string Type, string Id, int Limit)> List()
        {
            if (!V2) return [];
            var need = s_host->ItemList(null, 0);
            for (var tries = 0; need > 0 && tries < 3; tries++)
            {
                var buf = new byte[need];
                int got;
                fixed (byte* p = buf) got = s_host->ItemList(p, need);
                if (got < 0) return [];
                if (got > need)
                {
                    need = got;
                    continue;
                }
                var list = new List<(string, string, int)>();
                foreach (var line in Encoding.UTF8.GetString(buf, 0, got).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = line.Split('\t');
                    if (f.Length == 3 && int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit)) list.Add((f[0], f[1], limit));
                }
                return list;
            }
            return [];
        }

        /// <summary>Reads an item's base stack limit.</summary>
        /// <param name="type">Item type, like `supply`.</param>
        /// <param name="id">Item id, like `shovel`, or empty.</param>
        /// <param name="limit">The limit.</param>
        /// <returns>`Ok`, or why it could not read.</returns>
        public static ValueStatus TryGetStackLimit(string type, string id, out int limit)
        {
            limit = 0;
            if (!V2) return ValueStatus.Off;
            int v;
            ValueStatus status;
            fixed (byte* t = Utf8(type), i = Utf8(id)) status = (ValueStatus)s_host->ItemGet(t, i, &v);
            if (status == ValueStatus.Ok) limit = v;
            return status;
        }

        /// <summary>Writes an item's base stack limit, from 1 to 1,000,000. Needs a loaded campaign and is undone when it closes.</summary>
        /// <param name="type">Item type.</param>
        /// <param name="id">Item id, or empty.</param>
        /// <param name="limit">New limit.</param>
        /// <returns>`Ok`, or why nothing was written.</returns>
        public static ValueStatus SetStackLimit(string type, string id, int limit)
        {
            if (!V2) return ValueStatus.Off;
            fixed (byte* t = Utf8(type), i = Utf8(id)) return (ValueStatus)s_host->ItemSet(s_mod, t, i, limit);
        }

        /// <summary>Puts the game's limit back.</summary>
        /// <param name="type">Item type.</param>
        /// <param name="id">Item id, or empty.</param>
        /// <returns>`Ok`, or why it could not reset.</returns>
        public static ValueStatus ResetStackLimit(string type, string id)
        {
            if (!V2) return ValueStatus.Off;
            fixed (byte* t = Utf8(type), i = Utf8(id)) return (ValueStatus)s_host->ItemReset(s_mod, t, i);
        }
    }

    /// <summary>The roster cap. Set it from a `CampaignOpened` handler, since closing the campaign clears it.</summary>
    public static class Roster
    {
        /// <summary>Adds slots to the roster cap. It replaces this mod's earlier bonus. 0 clears it.</summary>
        /// <param name="bonus">Slots to add. May be negative.</param>
        /// <returns>`Ok`, or why it was refused.</returns>
        public static ValueStatus SetBonus(int bonus) => V2 ? (ValueStatus)s_host->RosterSetBonus(s_mod, bonus) : ValueStatus.Off;

        /// <summary>Fixes the roster cap before bonuses. The highest cap of all mods wins. 0 or less clears it.</summary>
        /// <param name="cap">The cap.</param>
        /// <returns>`Ok`, or why it was refused.</returns>
        public static ValueStatus SetCap(int cap) => V2 ? (ValueStatus)s_host->RosterSetCap(s_mod, cap) : ValueStatus.Off;

        /// <summary>Reads the caps from the last time the game asked.</summary>
        /// <param name="game">The game's own cap.</param>
        /// <param name="result">The cap DDLib gave the game.</param>
        /// <returns>`Ok`, or why it could not read.</returns>
        public static ValueStatus TryGet(out uint game, out uint result)
        {
            game = 0;
            result = 0;
            if (!V2) return ValueStatus.Off;
            uint g, r;
            var status = (ValueStatus)s_host->RosterGet(&g, &r);
            if (status != ValueStatus.Ok) return status;
            game = g;
            result = r;
            return status;
        }
    }
}
