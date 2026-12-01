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

/// <summary>The function table a mod gets in `ddlib_mod_init`. Mod ABI v1, so fields are only ever added at the end.</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct DDLibHost
{
    /// <summary>Size of this struct in bytes.</summary>
    public uint Size;

    /// <summary>ABI version. 1 for now.</summary>
    public uint Version;

    /// <summary>`log(mod, level, utf8)`. Level 0 info, 1 warn, 2 error.</summary>
    public delegate* unmanaged<nint, int, byte*, void> Log;

    /// <summary>`subscribe(mod, event_id, cb, user)`. Returns 0, or -1 for bad args. `cb(event_id, data, user)` gets `data` pointing to `{int from; int to;}`.</summary>
    public delegate* unmanaged<nint, int, nint, nint, int> Subscribe;

    /// <summary>`get_state()`. The current app state, or -1 if the state hook is off.</summary>
    public delegate* unmanaged<int> GetState;
}

/// <summary>Builds the host table and implements its functions.</summary>
public static unsafe class HostApi
{
    /// <summary>ABI version we give mods.</summary>
    public const uint Version = 1;

    /// <summary>Bus that `subscribe` adds to.</summary>
    private static EventBus? s_bus;

    /// <summary>Source for `get_state`.</summary>
    private static Func<int>? s_getState;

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
    /// <returns>The table.</returns>
    public static DDLibHost* Create(EventBus bus, Func<int> getState)
    {
        s_bus = bus;
        s_getState = getState;
        var host = (DDLibHost*)NativeMemory.AllocZeroed((nuint)sizeof(DDLibHost));
        host->Size = (uint)sizeof(DDLibHost);
        host->Version = Version;
        host->Log = &HostLog;
        host->Subscribe = &HostSubscribe;
        host->GetState = &HostGetState;
        return host;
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
}
