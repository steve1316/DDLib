namespace DDLib.Game;

/// <summary>Event ids. These numbers are part of the mod ABI, so never change them.</summary>
public enum GameEventId
{
    /// <summary>The app state changed.</summary>
    StateChanged = 1,

    /// <summary>A campaign is open and the player is in it.</summary>
    CampaignOpened = 2,

    /// <summary>The campaign was closed.</summary>
    CampaignClosed = 3,
}

/// <summary>One game event.</summary>
/// <param name="Id">What happened.</param>
/// <param name="From">State before the change.</param>
/// <param name="To">State after the change.</param>
public readonly record struct GameEvent(GameEventId Id, AppState From, AppState To);

/// <summary>Turns app state changes into campaign open and close events. Each open and each close fires once.</summary>
public sealed class CampaignTracker
{
    /// <summary>The current app state.</summary>
    public AppState Current { get; private set; } = AppState.None;

    /// <summary>True while a campaign is open.</summary>
    public bool InCampaign { get; private set; }

    /// <summary>Records a state change and returns the events it causes, `StateChanged` first.</summary>
    /// <param name="to">The new state.</param>
    /// <returns>The events, or none if the state did not change.</returns>
    public IReadOnlyList<GameEvent> OnTransition(AppState to)
    {
        if (to == Current) return [];
        var from = Current;
        Current = to;
        var events = new List<GameEvent>(2) { new(GameEventId.StateChanged, from, to) };
        if (!InCampaign && to is AppState.TownVisitStart or AppState.RaidStart)
        {
            InCampaign = true;
            events.Add(new(GameEventId.CampaignOpened, from, to));
        }
        else if (InCampaign && to is AppState.UnloadCampaign or AppState.Restart or AppState.FeFlowStart)
        {
            InCampaign = false;
            events.Add(new(GameEventId.CampaignClosed, from, to));
        }
        return events;
    }
}
