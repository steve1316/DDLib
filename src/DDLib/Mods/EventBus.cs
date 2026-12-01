using DDLib.Game;

namespace DDLib.Mods;

/// <summary>Sends game events to the handlers mods subscribed. A throwing handler is logged and the rest still run.</summary>
public sealed class EventBus
{
    /// <summary>One subscription.</summary>
    /// <param name="Mod">Mod handle.</param>
    /// <param name="Id">Event it wants.</param>
    /// <param name="Handler">What to call.</param>
    private readonly record struct Sub(nint Mod, GameEventId Id, Action<GameEvent> Handler);

    /// <summary>Guards writes to `_subs`.</summary>
    private readonly Lock _gate = new();

    /// <summary>Current subscriptions. Replaced on every change, so `Raise` can loop over it while handlers subscribe.</summary>
    private Sub[] _subs = [];

    /// <summary>Adds a handler for one event.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="id">Event to handle.</param>
    /// <param name="handler">What to call.</param>
    public void Subscribe(nint mod, GameEventId id, Action<GameEvent> handler)
    {
        lock (_gate) _subs = [.. _subs, new Sub(mod, id, handler)];
    }

    /// <summary>Drops every handler of a mod.</summary>
    /// <param name="mod">Mod handle.</param>
    public void RemoveMod(nint mod)
    {
        lock (_gate) _subs = [.. _subs.Where(s => s.Mod != mod)];
    }

    /// <summary>Calls every handler for this event, in subscribe order.</summary>
    /// <param name="e">The event.</param>
    public void Raise(GameEvent e)
    {
        foreach (var s in Volatile.Read(ref _subs))
        {
            if (s.Id != e.Id) continue;
            try
            {
                s.Handler(e);
            }
            catch (Exception ex)
            {
                Log.Write(ModRegistry.Name(s.Mod), 2, $"{e.Id} handler threw {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
