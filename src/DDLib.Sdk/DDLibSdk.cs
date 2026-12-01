// DDLib mod SDK. Reference DDLib.Sdk from a NativeAOT mod project, then export `ddlib_mod_init` and call `DDLibMod.Init` from it.
using System.Runtime.InteropServices;
using System.Text;

namespace DDLib.Sdk;

/// <summary>Talks to DDLib. One per mod DLL.</summary>
public static unsafe class DDLibMod
{
    /// <summary>The host table, mod ABI v1.</summary>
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
    }

    /// <summary>The host table, or null before `Init`.</summary>
    private static Host* s_host;

    /// <summary>Our mod handle.</summary>
    private static nint s_mod;

    /// <summary>Handlers. The index is the `user` value given to the host.</summary>
    private static readonly List<Action<GameEvent>> Handlers = [];

    /// <summary>Connects to DDLib. Call it first, from `ddlib_mod_init`.</summary>
    /// <param name="host">The `host` argument of `ddlib_mod_init`.</param>
    /// <param name="mod">The `mod` argument of `ddlib_mod_init`.</param>
    /// <returns>False if the host is missing or too old.</returns>
    public static bool Init(nint host, nint mod)
    {
        var h = (Host*)host;
        if (h == null || h->Version < 1 || h->Size < sizeof(Host)) return false;
        s_host = h;
        s_mod = mod;
        return true;
    }

    /// <summary>Writes a line to `ddlib.log`, tagged with this mod's name.</summary>
    /// <param name="msg">The message.</param>
    /// <param name="level">0 info, 1 warn, 2 error.</param>
    public static void Log(string msg, int level = 0)
    {
        if (s_host == null) return;
        var bytes = Encoding.UTF8.GetBytes(msg + "\0");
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
            try
            {
                Log($"{(GameEventId)id} handler threw {ex.GetType().Name}: {ex.Message}", 2);
            }
            catch
            {
            }
        }
    }
}
