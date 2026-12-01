using DDLib.Mods;
using DDLib.Sdk;
using Xunit;
using G = DDLib.Game;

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

        bus.Raise(new G.GameEvent(G.GameEventId.StateChanged, G.AppState.LoadCampaign, G.AppState.TownVisitStart));

        Assert.Equal(new GameEvent(GameEventId.StateChanged, AppState.LoadCampaign, AppState.TownVisitStart), got);
    }

    /// <summary>A throwing handler is caught in the mod and logged under its name.</summary>
    [Fact]
    public void Sdk_HandlerThrows_IsCaughtAndLogged()
    {
        var bus = new EventBus();
        Assert.True(DDLibMod.Init((nint)HostApi.Create(bus, () => 0), ModRegistry.Add("sdkmod")));
        Assert.True(DDLibMod.On(GameEventId.StateChanged, _ => throw new InvalidOperationException("sdkboom")));

        bus.Raise(new G.GameEvent(G.GameEventId.StateChanged, G.AppState.None, G.AppState.LoadCampaign));

        Assert.Contains("[sdkmod] ERROR", _log.Text);
        Assert.Contains("sdkboom", _log.Text);
    }
}
