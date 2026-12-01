using System.Runtime.InteropServices;
using DDLib.Hooks;
using DDLib.Mods;

namespace DDLib.Game;

/// <summary>Turns a new state from the game into tracker events on the bus.</summary>
/// <param name="tracker">Campaign tracker.</param>
/// <param name="bus">Bus to raise events on.</param>
public sealed class StateHandler(CampaignTracker tracker, EventBus bus)
{
    /// <summary>True once an unknown state was logged.</summary>
    private bool _warned;

    /// <summary>The tracker this handler feeds.</summary>
    public CampaignTracker Tracker => tracker;

    /// <summary>Handles the game's current state. A repeat of the last state does nothing, and a state outside 0-27 is logged once and ignored.</summary>
    /// <param name="state">The game's current state.</param>
    public void Handle(int state)
    {
        if (state is < 0 or > (int)AppState.PlayPostRaidVideo)
        {
            if (!_warned) Log.Warn($"ignoring unknown state {state}");
            _warned = true;
            return;
        }
        var events = tracker.OnTransition((AppState)state);
        if (events.Count == 0) return;
        Log.Info($"state {events[0].From} -> {events[0].To}");
        foreach (var e in events) bus.Raise(e);
    }
}

/// <summary>Hooks the game's per-frame app state update so every state change goes through a `StateHandler`.</summary>
public static unsafe class StateHook
{
    /// <summary>Trampoline to the original function, or 0 before install.</summary>
    private static nint s_orig;

    /// <summary>Address of the current state global.</summary>
    private static int* s_current;

    /// <summary>Handler the detour feeds.</summary>
    private static StateHandler? s_handler;

    /// <summary>Current app state, or -1 while the hook is off.</summary>
    private static volatile int s_state = -1;

    /// <summary>Current app state, or -1 while the hook is off.</summary>
    public static int CurrentState => s_state;

    /// <summary>Installs the hook. Logs why if it cannot.</summary>
    /// <param name="img">The game image. It must be the known build.</param>
    /// <param name="tracker">Campaign tracker.</param>
    /// <param name="bus">Bus to raise events on.</param>
    /// <returns>True if the hook is on.</returns>
    public static bool Install(GameImage img, CampaignTracker tracker, EventBus bus)
    {
        if (s_handler != null) return true;
        s_handler = new StateHandler(tracker, bus);
        s_current = (int*)(img.Base + Addresses.CurrentStateRva);
        var orig = Detour.Install(img.Base + Addresses.StateUpdateRva, Addresses.StateUpdateBytes, (nint)(delegate* unmanaged<void>)&StateUpdateDetour, out var error);
        if (orig == 0)
        {
            s_handler = null;
            Log.Error($"state hook not installed: {error}");
            return false;
        }
        Volatile.Write(ref s_orig, orig);
        s_state = (int)tracker.Current;
        Log.Info("state hook installed");
        return true;
    }

    /// <summary>Runs in place of the state update. Reads the state the update is about to enter, calls the original, then handles that state.</summary>
    [UnmanagedCallersOnly]
    private static void StateUpdateDetour()
    {
        var current = *s_current;

        // The jump is written just before `s_orig` is set, so the game thread may get here first.
        var orig = Volatile.Read(ref s_orig);
        while (orig == 0)
        {
            Thread.SpinWait(20);
            orig = Volatile.Read(ref s_orig);
        }
        ((delegate* unmanaged<void>)orig)();

        try
        {
            var handler = s_handler!;
            handler.Handle(current);
            s_state = (int)handler.Tracker.Current;
        }
        catch (Exception ex)
        {
            Log.Error($"state hook threw {ex.GetType().Name}: {ex.Message}");
        }
    }
}
