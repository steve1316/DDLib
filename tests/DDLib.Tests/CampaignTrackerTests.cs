using DDLib.Game;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for `CampaignTracker`.</summary>
public sealed class CampaignTrackerTests
{
    /// <summary>Feeds states in order and returns the event ids from the last one.</summary>
    /// <param name="t">The tracker.</param>
    /// <param name="states">States to feed.</param>
    /// <returns>Event ids from the last state.</returns>
    private static GameEventId[] Feed(CampaignTracker t, params AppState[] states)
    {
        IReadOnlyList<GameEvent> last = [];
        foreach (var s in states) last = t.OnTransition(s);
        return [.. last.Select(e => e.Id)];
    }

    /// <summary>Feeds states in order and returns every event id.</summary>
    /// <param name="t">The tracker.</param>
    /// <param name="states">States to feed.</param>
    /// <returns>All event ids.</returns>
    private static GameEventId[] FeedAll(CampaignTracker t, params AppState[] states) => [.. states.SelectMany(s => t.OnTransition(s)).Select(e => e.Id)];

    /// <summary>Returns a tracker that has just opened a campaign.</summary>
    /// <returns>The tracker.</returns>
    private static CampaignTracker Opened()
    {
        var t = new CampaignTracker();
        Feed(t, AppState.LoadCampaign, AppState.TownVisitStart);
        Assert.True(t.InCampaign);
        return t;
    }

    /// <summary>Loading a campaign then reaching town opens it.</summary>
    [Fact]
    public void LoadThenTown_Opens()
    {
        var t = new CampaignTracker();

        Assert.Equal([GameEventId.StateChanged], Feed(t, AppState.LoadCampaign));
        Assert.False(t.InCampaign);

        var events = t.OnTransition(AppState.TownVisitStart);
        Assert.Equal([GameEventId.StateChanged, GameEventId.CampaignOpened], events.Select(e => e.Id));
        Assert.Equal(new GameEvent(GameEventId.StateChanged, AppState.LoadCampaign, AppState.TownVisitStart), events[0]);
        Assert.True(t.InCampaign);
        Assert.Equal(AppState.TownVisitStart, t.Current);
    }

    /// <summary>Going on a raid inside a campaign does not open it again.</summary>
    [Fact]
    public void RaidWhileInCampaign_DoesNotReopen()
    {
        var t = Opened();

        var ids = FeedAll(t, AppState.TownVisitFinish, AppState.RaidLoad, AppState.RaidStart);

        Assert.DoesNotContain(GameEventId.CampaignOpened, ids);
        Assert.True(t.InCampaign);
    }

    /// <summary>Unloading closes once, and the title screen after it does not close again.</summary>
    [Fact]
    public void Unload_ClosesOnce()
    {
        var t = Opened();

        Assert.Equal([GameEventId.StateChanged, GameEventId.CampaignClosed], Feed(t, AppState.UnloadCampaign));
        Assert.False(t.InCampaign);
        Assert.Equal([GameEventId.StateChanged], Feed(t, AppState.FeFlowStart));
    }

    /// <summary>A restart closes the campaign.</summary>
    [Fact]
    public void Restart_Closes()
    {
        var t = Opened();

        Assert.Equal([GameEventId.StateChanged, GameEventId.CampaignClosed], Feed(t, AppState.Restart));
        Assert.False(t.InCampaign);
    }

    /// <summary>Going straight to the title screen closes the campaign.</summary>
    [Fact]
    public void FeFlowStart_Closes()
    {
        var t = Opened();

        Assert.Equal([GameEventId.StateChanged, GameEventId.CampaignClosed], Feed(t, AppState.FeFlowStart));
        Assert.False(t.InCampaign);
    }

    /// <summary>Open, close, open fires each event once per change.</summary>
    [Fact]
    public void OpenCloseOpen_FiresEachTime()
    {
        var t = new CampaignTracker();

        var ids = FeedAll(t, AppState.LoadCampaign, AppState.TownVisitStart, AppState.UnloadCampaign, AppState.FeFlowStart, AppState.LoadCampaign, AppState.RaidStart);

        Assert.Equal(2, ids.Count(i => i == GameEventId.CampaignOpened));
        Assert.Equal(1, ids.Count(i => i == GameEventId.CampaignClosed));
        Assert.True(t.InCampaign);
    }

    /// <summary>Unloading outside a campaign does not close anything.</summary>
    [Fact]
    public void UnloadWhenNotInCampaign_DoesNotClose()
    {
        var t = new CampaignTracker();

        Assert.Equal([GameEventId.StateChanged], Feed(t, AppState.UnloadCampaign));
    }

    /// <summary>The same state twice in a row gives nothing the second time.</summary>
    [Fact]
    public void SameStateTwice_NoEvents()
    {
        var t = Opened();

        Assert.Empty(t.OnTransition(AppState.TownVisitStart));
    }
}
