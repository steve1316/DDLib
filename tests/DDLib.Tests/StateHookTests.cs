using DDLib.Game;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for `StateHandler`, the part of the state hook that runs after the original, and for `StateHook`.</summary>
public sealed class StateHookTests : IDisposable
{
    /// <summary>Log for this test.</summary>
    private readonly TestLog _log = new();

    /// <summary>Cleans up the log.</summary>
    public void Dispose() => _log.Dispose();

    /// <summary>Makes a bus that records every event it raises.</summary>
    /// <param name="got">Where events go.</param>
    /// <returns>The bus.</returns>
    private static EventBus Recording(List<GameEvent> got)
    {
        var bus = new EventBus();
        var mod = ModRegistry.Add("recorder");
        foreach (var id in Enum.GetValues<GameEventId>()) bus.Subscribe(mod, id, got.Add);
        return bus;
    }

    /// <summary>A valid state runs the tracker, raises its events in order and logs the change.</summary>
    [Fact]
    public void Handle_ValidState_RaisesTrackerEventsInOrder()
    {
        var got = new List<GameEvent>();
        var bus = Recording(got);
        var handler = new StateHandler(new CampaignTracker(), bus);

        handler.Handle((int)AppState.LoadCampaign);
        handler.Handle((int)AppState.TownVisitStart);

        Assert.Equal([GameEventId.StateChanged, GameEventId.StateChanged, GameEventId.CampaignOpened], got.Select(e => e.Id));
        Assert.Contains("state LoadCampaign -> TownVisitStart", _log.Text);
    }

    /// <summary>A state outside 0-27 raises nothing and is logged only once.</summary>
    [Fact]
    public void Handle_UnknownState_IgnoredAndLoggedOnce()
    {
        var got = new List<GameEvent>();
        var bus = Recording(got);
        var tracker = new CampaignTracker();
        var handler = new StateHandler(tracker, bus);

        handler.Handle(99);
        handler.Handle(-5);

        Assert.Empty(got);
        Assert.Equal(AppState.None, tracker.Current);
        Assert.Single(_log.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries), l => l.Contains("unknown state"));
    }

    /// <summary>The detour passes the same state every frame. Only the first one raises events.</summary>
    [Fact]
    public void Handle_SameStateEveryFrame_RaisesOnce()
    {
        var got = new List<GameEvent>();
        var handler = new StateHandler(new CampaignTracker(), Recording(got));

        handler.Handle((int)AppState.TownVisitUpdate);
        handler.Handle((int)AppState.TownVisitUpdate);

        Assert.Single(got);
        Assert.Single(_log.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries), l => l.Contains("state None -> TownVisitUpdate"));
    }

    /// <summary>`CurrentState` is -1 before the hook is installed.</summary>
    [Fact]
    public void CurrentState_MinusOneBeforeInstall()
    {
        Assert.Equal(-1, StateHook.CurrentState);
    }

    /// <summary>The update callback is told about a close once, before the game's update for the closing state and before any close event.</summary>
    [Fact]
    public void BeforeUpdate_ClosingState_ToldOnce()
    {
        var order = new List<string>();
        var bus = new EventBus();
        bus.Subscribe(ModRegistry.Add("closer2"), GameEventId.CampaignClosed, _ => order.Add("closed"));
        var handler = new StateHandler(new CampaignTracker(), bus, beforeUpdate: closing => { if (closing) order.Add("before"); });

        handler.BeforeUpdate((int)AppState.TownVisitStart);
        handler.Handle((int)AppState.TownVisitStart);
        handler.BeforeUpdate((int)AppState.TownVisitUpdate);
        handler.Handle((int)AppState.TownVisitUpdate);
        Assert.Empty(order);

        handler.BeforeUpdate((int)AppState.UnloadCampaign);
        Assert.Equal(["before"], order);
        handler.Handle((int)AppState.UnloadCampaign);
        handler.BeforeUpdate((int)AppState.UnloadCampaign);
        handler.BeforeUpdate((int)AppState.FeFlowStart);
        Assert.Equal(["before", "closed"], order);
    }

    /// <summary>With no campaign open, or for a state outside the known range, the update callback is never told about a close.</summary>
    [Fact]
    public void BeforeUpdate_NoCampaignOrBadState_DoesNothing()
    {
        var calls = 0;
        var handler = new StateHandler(new CampaignTracker(), new EventBus(), beforeUpdate: closing => calls += closing ? 1 : 0);

        handler.BeforeUpdate((int)AppState.FeFlowStart);
        handler.Handle((int)AppState.RaidStart);
        handler.BeforeUpdate(99);
        handler.BeforeUpdate(-1);

        Assert.Equal(0, calls);
    }
}
