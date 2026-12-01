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

    /// <summary>Handles a new state. A state outside 0-27 is logged once and ignored.</summary>
    /// <param name="state">The state the game moved to.</param>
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

/// <summary>Hooks `Darkest::SetNextState` so every app state change goes through a `StateHandler`.</summary>
public static unsafe class StateHook
{
    /// <summary>Trampoline to the original function, or 0 before install.</summary>
    private static nint s_orig;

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
        var orig = Detour.Install(img.Base + Addresses.SetNextStateRva, Addresses.SetNextStateBytes, (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&SetNextStateDetour, out var error);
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

    /// <summary>Runs in place of `SetNextState`. Reads the pending state, calls the original, then handles the change.</summary>
    /// <param name="app">The app object.</param>
    /// <param name="a2">Passed through.</param>
    /// <param name="a3">Passed through.</param>
    /// <param name="a4">Passed through.</param>
    /// <returns>The original's result.</returns>
    [UnmanagedCallersOnly]
    private static nint SetNextStateDetour(nint app, nint a2, nint a3, nint a4)
    {
        var pending = *(int*)(app + Addresses.AppPendingStateOffset);

        // The jump is written just before `s_orig` is set, so another thread may get here first.
        var orig = Volatile.Read(ref s_orig);
        while (orig == 0)
        {
            Thread.SpinWait(20);
            orig = Volatile.Read(ref s_orig);
        }
        var r = ((delegate* unmanaged<nint, nint, nint, nint, nint>)orig)(app, a2, a3, a4);

        try
        {
            var handler = s_handler!;
            handler.Handle(pending);
            s_state = (int)handler.Tracker.Current;
        }
        catch (Exception ex)
        {
            Log.Error($"state hook threw {ex.GetType().Name}: {ex.Message}");
        }
        return r;
    }
}
