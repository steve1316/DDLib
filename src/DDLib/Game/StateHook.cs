using System.Runtime.InteropServices;
using DDLib.Hooks;
using DDLib.Mods;

namespace DDLib.Game;

/// <summary>Turns a new state from the game into tracker events on the bus.</summary>
/// <param name="tracker">Campaign tracker.</param>
/// <param name="bus">Bus to raise events on.</param>
/// <param name="beforeUpdate">Runs on the game thread before each update. Its argument is true when that update closes the campaign, while the data is still loaded.</param>
public sealed class StateHandler(CampaignTracker tracker, EventBus bus, Action<bool>? beforeUpdate = null)
{
    /// <summary>True once an unknown state was logged.</summary>
    private bool _warned;

    /// <summary>The tracker this handler feeds.</summary>
    public CampaignTracker Tracker => tracker;

    /// <summary>True for a state in the known range, 0-27.</summary>
    /// <param name="state">The raw state.</param>
    /// <returns>The answer.</returns>
    private static bool IsKnown(int state) => state is >= 0 and <= (int)AppState.PlayPostRaidVideo;

    /// <summary>Runs before the game's update for a state. Tells `beforeUpdate` whether that state will close the campaign.</summary>
    /// <param name="state">The state the game is about to run.</param>
    public void BeforeUpdate(int state) => beforeUpdate?.Invoke(IsKnown(state) && tracker.WillClose((AppState)state));

    /// <summary>Handles the game's current state. A repeat of the last state does nothing, and a state outside 0-27 is logged once and ignored.</summary>
    /// <param name="state">The game's current state.</param>
    public void Handle(int state)
    {
        if (!IsKnown(state))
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
    /// <param name="beforeUpdate">Runs before each update, told whether it closes the campaign.</param>
    /// <returns>True if the hook is on.</returns>
    public static bool Install(GameImage img, CampaignTracker tracker, EventBus bus, Action<bool>? beforeUpdate = null)
    {
        if (s_handler != null) return true;
        s_handler = new StateHandler(tracker, bus, beforeUpdate);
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

    /// <summary>Runs in place of the state update. Reads the state the update is about to enter, restores values if it closes the campaign, calls the original, then handles that state.</summary>
    [UnmanagedCallersOnly]
    private static void StateUpdateDetour()
    {
        var current = *s_current;

        // The original frees the campaign's data on a closing state, so the restore must run first.
        try
        {
            s_handler?.BeforeUpdate(current);
        }
        catch (Exception ex)
        {
            Log.Error($"before update threw {ex.GetType().Name}: {ex.Message}");
        }

        ((delegate* unmanaged<void>)Detour.WaitForOriginal(ref s_orig))();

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
