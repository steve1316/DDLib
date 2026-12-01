using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the mod SDK, run against the real host table.</summary>
public sealed unsafe class SdkTests : IDisposable
{
    /// <summary>Log for this test.</summary>
    private readonly TestLog _log = new();

    /// <summary>Cleans up the log.</summary>
    public void Dispose() => _log.Dispose();

    /// <summary>`Init` refuses a null host, an old version or a short table.</summary>
    [Fact]
    public void Sdk_Init_RejectsOldOrNullHost()
    {
        var mod = ModRegistry.Add("initmod");
        var copy = *HostApi.Create(new EventBus(), () => 0);

        Assert.False(DDLibMod.Init(0, mod));

        copy.Version = 0;
        Assert.False(DDLibMod.Init((nint)(&copy), mod));

        copy.Version = 1;
        copy.Size = 8;
        Assert.False(DDLibMod.Init((nint)(&copy), mod));

        Assert.True(DDLibMod.Init((nint)HostApi.Create(new EventBus(), () => 0), mod));
    }

    /// <summary>A handler gets the event with its states.</summary>
    [Fact]
    public void Sdk_On_GetsEvent()
    {
        var bus = new EventBus();
        Assert.True(DDLibMod.Init((nint)HostApi.Create(bus, () => 0), ModRegistry.Add("onmod")));
        GameEvent? got = null;
        Assert.True(DDLibMod.On(GameEventId.StateChanged, e => got = e));

        bus.Raise(new GameEvent(GameEventId.StateChanged, AppState.LoadCampaign, AppState.TownVisitStart));

        Assert.Equal(new GameEvent(GameEventId.StateChanged, AppState.LoadCampaign, AppState.TownVisitStart), got);
    }

    /// <summary>A throwing handler is caught in the mod and logged under its name.</summary>
    [Fact]
    public void Sdk_HandlerThrows_IsCaughtAndLogged()
    {
        var bus = new EventBus();
        Assert.True(DDLibMod.Init((nint)HostApi.Create(bus, () => 0), ModRegistry.Add("sdkmod")));
        Assert.True(DDLibMod.On(GameEventId.StateChanged, _ => throw new InvalidOperationException("sdkboom")));

        bus.Raise(new GameEvent(GameEventId.StateChanged, AppState.None, AppState.LoadCampaign));

        Assert.Contains("[sdkmod] ERROR", _log.Text);
        Assert.Contains("sdkboom", _log.Text);
    }

    /// <summary>`Start` returns 0 when setup works, and 1 with a logged error when setup throws or the host is missing.</summary>
    [Fact]
    public void Sdk_Start_GuardsSetup()
    {
        var host = (nint)HostApi.Create(new EventBus(), () => 0);

        Assert.Equal(0, DDLibMod.Start(host, ModRegistry.Add("startok"), () => true));
        Assert.Equal(1, DDLibMod.Start(host, ModRegistry.Add("startfalse"), () => false));
        Assert.Equal(1, DDLibMod.Start(0, ModRegistry.Add("startnohost"), () => true));
        Assert.Equal(1, DDLibMod.Start(host, ModRegistry.Add("startboom"), () => throw new InvalidOperationException("setupboom")));

        Assert.Contains("[startboom] ERROR", _log.Text);
        Assert.Contains("setupboom", _log.Text);
    }

    /// <summary>A v1 host, or a v2 version with a v1-sized table, connects but every v2 call is off.</summary>
    [Fact]
    public void V1Host_V2Calls_ReturnOff()
    {
        using var game = new FakeGame();
        var copy = *HostApi.Create(new EventBus(), () => 0, game.Api);
        var mod = ModRegistry.Add("v1mod");

        copy.Version = 1;
        Assert.True(DDLibMod.Init((nint)(&copy), mod));
        Assert.Equal(ValueStatus.Off, DDLibMod.Rules.Set("f", 2));
        Assert.Equal(ValueStatus.Off, DDLibMod.Items.SetStackLimit("provision", "", 20));
        Assert.Equal(ValueStatus.Off, DDLibMod.Roster.SetBonus(1));
        Assert.Empty(DDLibMod.Rules.Keys);
        Assert.Empty(DDLibMod.Items.List());

        copy.Version = 2;
        copy.Size = 32;
        Assert.True(DDLibMod.Init((nint)(&copy), mod));
        Assert.Equal(ValueStatus.Off, DDLibMod.Rules.TryGet("f", out _));
        Assert.Equal(1.5f, *(float*)(game.RulesMem + 0x10));
    }

    /// <summary>Rules list, read, write and reset through a real host table.</summary>
    [Fact]
    public void Rules_RoundTrip()
    {
        using var game = new FakeGame();
        Assert.True(DDLibMod.Init((nint)HostApi.Create(new EventBus(), () => 0, game.Api), ModRegistry.Add("rulesmod")));

        Assert.Equal([("f", RuleType.Float), ("i", RuleType.Int)], DDLibMod.Rules.Keys);
        Assert.Equal(ValueStatus.Ok, DDLibMod.Rules.Set("f", 2.5));
        Assert.Equal(ValueStatus.Ok, DDLibMod.Rules.TryGet("f", out var v));
        Assert.Equal(2.5, v);
        Assert.Equal(ValueStatus.Ok, DDLibMod.Rules.Reset("f"));
        Assert.Equal(1.5f, *(float*)(game.RulesMem + 0x10));
        Assert.Equal(ValueStatus.Unknown, DDLibMod.Rules.Set("nope", 1));
    }

    /// <summary>Items list, read, write and reset through a real host table.</summary>
    [Fact]
    public void Items_RoundTrip()
    {
        using var game = new FakeGame();
        Assert.True(DDLibMod.Init((nint)HostApi.Create(new EventBus(), () => 0, game.Api), ModRegistry.Add("itemsmod")));

        Assert.Equal([("provision", "", 12), ("supply", "shovel", 4)], DDLibMod.Items.List());
        Assert.Equal(ValueStatus.Ok, DDLibMod.Items.SetStackLimit("supply", "shovel", 8));
        Assert.Equal(ValueStatus.Ok, DDLibMod.Items.TryGetStackLimit("supply", "shovel", out var limit));
        Assert.Equal(8, limit);
        Assert.Equal(ValueStatus.Ok, DDLibMod.Items.ResetStackLimit("supply", "shovel"));
        Assert.Equal(ValueStatus.Ok, DDLibMod.Items.TryGetStackLimit("supply", "shovel", out limit));
        Assert.Equal(4, limit);
    }

    /// <summary>A roster bonus and cap set through the SDK reach the slots.</summary>
    [Fact]
    public void Roster_SetBonus_ReachesSlots()
    {
        using var game = new FakeGame();
        Assert.True(DDLibMod.Init((nint)HostApi.Create(new EventBus(), () => 0, game.Api), ModRegistry.Add("rostersdk")));

        Assert.Equal(ValueStatus.Ok, DDLibMod.Roster.SetBonus(2));
        Assert.Equal(12u, game.Api.Roster.Apply(10));
        Assert.Equal(ValueStatus.Ok, DDLibMod.Roster.SetCap(20));
        Assert.Equal(22u, game.Api.Roster.Apply(10));
    }
}
