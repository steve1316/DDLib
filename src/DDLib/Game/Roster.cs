using System.Runtime.InteropServices;
using DDLib.Hooks;

namespace DDLib.Game;

/// <summary>Each mod's roster bonus and cap. Runs on the game thread only.</summary>
public sealed class RosterSlots
{
    /// <summary>Bonus per mod.</summary>
    private readonly Dictionary<nint, int> _bonus = [];

    /// <summary>Cap per mod.</summary>
    private readonly Dictionary<nint, int> _cap = [];

    /// <summary>True once `RosterHook` is installed with these slots. While false, nothing reads them.</summary>
    public bool Hooked { get; set; }

    /// <summary>Sets one mod's bonus. It replaces that mod's earlier bonus. 0 clears it.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="bonus">Slots to add. May be negative.</param>
    public void SetBonus(nint mod, int bonus)
    {
        if (bonus == 0) _bonus.Remove(mod);
        else _bonus[mod] = bonus;
    }

    /// <summary>Sets one mod's fixed cap. 0 or less clears it.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="cap">The cap.</param>
    public void SetCap(nint mod, int cap)
    {
        if (cap <= 0) _cap.Remove(mod);
        else _cap[mod] = cap;
    }

    /// <summary>Drops every mod's bonus and cap.</summary>
    public void Clear()
    {
        _bonus.Clear();
        _cap.Clear();
    }

    /// <summary>Works out the roster cap: the highest mod cap, or the game's value, plus every bonus. Never below 1 and never past `uint.MaxValue`.</summary>
    /// <param name="game">The game's own cap.</param>
    /// <returns>The cap to give the game.</returns>
    public uint Apply(uint game)
    {
        long v = game;
        if (_cap.Count > 0)
        {
            v = 0;
            foreach (var c in _cap.Values) v = Math.Max(v, c);
        }
        foreach (var b in _bonus.Values) v += b;
        return (uint)Math.Clamp(v, 1, uint.MaxValue);
    }
}

/// <summary>Hooks `GetRosterLimitMax` so `RosterSlots` decides the roster cap.</summary>
public static unsafe class RosterHook
{
    /// <summary>Trampoline to the original, or 0 before install.</summary>
    private static nint s_orig;

    /// <summary>Slots the detour applies.</summary>
    private static RosterSlots? s_slots;

    /// <summary>True once the hook is in.</summary>
    public static bool On => s_orig != 0;

    /// <summary>The game's own cap from the last call.</summary>
    public static uint LastGame { get; private set; }

    /// <summary>The cap DDLib gave the game on the last call.</summary>
    public static uint LastResult { get; private set; }

    /// <summary>Installs the hook. Logs why if it cannot.</summary>
    /// <param name="img">The game image. It must be the known build.</param>
    /// <param name="slots">Slots to apply.</param>
    /// <returns>True if the hook is on.</returns>
    public static bool Install(GameImage img, RosterSlots slots)
    {
        if (On) return true;
        s_slots = slots;
        var orig = Detour.Install(img.Base + Addresses.RosterMaxRva, Addresses.RosterMaxBytes, (nint)(delegate* unmanaged<nint, uint>)&Detoured, out var error);
        if (orig == 0)
        {
            Log.Error($"roster hook not installed: {error}");
            return false;
        }
        Volatile.Write(ref s_orig, orig);
        slots.Hooked = true;
        Log.Info("roster hook installed");
        return true;
    }

    /// <summary>Runs in place of `GetRosterLimitMax`. Calls the original, then applies the slots. On any error it returns the game's value.</summary>
    /// <param name="self">The game's `this`, passed through.</param>
    /// <returns>The roster cap.</returns>
    [UnmanagedCallersOnly]
    private static uint Detoured(nint self)
    {
        var game = ((delegate* unmanaged<nint, uint>)Detour.WaitForOriginal(ref s_orig))(self);
        try
        {
            var result = s_slots?.Apply(game) ?? game;
            LastGame = game;
            LastResult = result;
            return result;
        }
        catch
        {
            return game;
        }
    }
}
