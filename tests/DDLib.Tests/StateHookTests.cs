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
}
