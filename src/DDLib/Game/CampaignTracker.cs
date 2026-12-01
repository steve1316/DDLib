namespace DDLib.Game;

/// <summary>Turns app state changes into campaign open and close events. Each open and each close fires once.</summary>
public sealed class CampaignTracker
{
    /// <summary>The current app state.</summary>
    public AppState Current { get; private set; } = AppState.None;

    /// <summary>True while a campaign is open.</summary>
    public bool InCampaign { get; private set; }

    /// <summary>True if moving to this state will close the open campaign. Changes nothing.</summary>
    /// <param name="to">The state the game is about to run.</param>
    /// <returns>The answer.</returns>
    public bool WillClose(AppState to) => InCampaign && to is AppState.UnloadCampaign or AppState.Restart or AppState.FeFlowStart;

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
        else if (WillClose(to))
        {
            InCampaign = false;
            events.Add(new(GameEventId.CampaignClosed, from, to));
        }
        return events;
    }
}
