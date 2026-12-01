using DDLib.Game;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for `EventBus`.</summary>
public sealed class EventBusTests : IDisposable
{
    /// <summary>A state change event to raise.</summary>
    private static readonly GameEvent Changed = new(GameEventId.StateChanged, AppState.None, AppState.LoadCampaign);

    /// <summary>Log for this test.</summary>
    private readonly TestLog _log = new();

    /// <summary>Cleans up the log.</summary>
    public void Dispose() => _log.Dispose();

    /// <summary>A throwing handler is logged under its mod, and the next handler still runs.</summary>
    [Fact]
    public void Raise_HandlerThrows_OthersStillRun_AndErrorLogged()
    {
        var bus = new EventBus();
        var bad = ModRegistry.Add("badmod");
        var good = ModRegistry.Add("goodmod");
        var ran = 0;
        bus.Subscribe(bad, GameEventId.StateChanged, _ => throw new InvalidOperationException("boom"));
        bus.Subscribe(good, GameEventId.StateChanged, _ => ran++);

        bus.Raise(Changed);

        Assert.Equal(1, ran);
        Assert.Contains("[badmod] ERROR", _log.Text);
        Assert.Contains("boom", _log.Text);
    }

    /// <summary>Removing a mod drops its handlers and keeps the others.</summary>
    [Fact]
    public void RemoveMod_DropsOnlyThatMod()
    {
        var bus = new EventBus();
        var a = ModRegistry.Add("a");
        var b = ModRegistry.Add("b");
        int ranA = 0, ranB = 0;
        bus.Subscribe(a, GameEventId.StateChanged, _ => ranA++);
        bus.Subscribe(b, GameEventId.StateChanged, _ => ranB++);

        bus.RemoveMod(a);
        bus.Raise(Changed);

        Assert.Equal(0, ranA);
        Assert.Equal(1, ranB);
    }

    /// <summary>A handler added during a raise runs from the next raise.</summary>
    [Fact]
    public void SubscribeDuringRaise_DoesNotBreak()
    {
        var bus = new EventBus();
        var mod = ModRegistry.Add("late");
        var late = 0;
        var added = false;
        bus.Subscribe(mod, GameEventId.StateChanged, _ =>
        {
            if (added) return;
            added = true;
            bus.Subscribe(mod, GameEventId.StateChanged, _ => late++);
        });

        bus.Raise(Changed);
        Assert.Equal(0, late);

        bus.Raise(Changed);
        Assert.Equal(1, late);
    }

    /// <summary>A handler only gets the event it asked for.</summary>
    [Fact]
    public void Raise_OnlyMatchingEventId()
    {
        var bus = new EventBus();
        var mod = ModRegistry.Add("picky");
        var opened = 0;
        bus.Subscribe(mod, GameEventId.CampaignOpened, _ => opened++);

        bus.Raise(Changed);

        Assert.Equal(0, opened);
    }
}
