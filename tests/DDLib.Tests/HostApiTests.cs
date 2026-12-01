using System.Runtime.InteropServices;
using System.Text;
using DDLib.Game;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the `DDLibHost` table, called the way a native mod calls it.</summary>
public sealed unsafe class HostApiTests : IDisposable
{
    /// <summary>Last callback args: event id, from, to, user.</summary>
    private static (int Id, int From, int To, nint User) s_got;

    /// <summary>Log for this test.</summary>
    private readonly TestLog _log = new();

    /// <summary>Cleans up the log.</summary>
    public void Dispose() => _log.Dispose();

    /// <summary>A native event callback that records its args.</summary>
    /// <param name="id">Event id.</param>
    /// <param name="data">Points to `{from, to}`.</param>
    /// <param name="user">Mod value.</param>
    [UnmanagedCallersOnly]
    private static void Record(int id, nint data, nint user)
    {
        var pair = (int*)data;
        s_got = (id, pair[0], pair[1], user);
    }

    /// <summary>The callback as a raw pointer.</summary>
    private static nint RecordPtr => (nint)(delegate* unmanaged<int, nint, nint, void>)&Record;

    /// <summary>An unknown event id or a null callback is refused.</summary>
    [Fact]
    public void Host_Subscribe_BadArgs_ReturnsMinusOne()
    {
        var host = HostApi.Create(new EventBus(), () => 0);
        var mod = ModRegistry.Add("argmod");

        Assert.Equal(-1, host->Subscribe(mod, 99, RecordPtr, 0));
        Assert.Equal(-1, host->Subscribe(mod, (int)GameEventId.StateChanged, 0, 0));
        Assert.Equal(-1, host->Subscribe(0, (int)GameEventId.StateChanged, RecordPtr, 0));
        Assert.Equal(0, host->Subscribe(mod, (int)GameEventId.StateChanged, RecordPtr, 0));
    }

    /// <summary>A subscribed callback gets the event id, `{from, to}` and its user value.</summary>
    [Fact]
    public void Host_Subscribe_CallbackGetsFromTo()
    {
        var bus = new EventBus();
        var host = HostApi.Create(bus, () => 0);
        var mod = ModRegistry.Add("cbmod");
        Assert.Equal(0, host->Subscribe(mod, (int)GameEventId.CampaignOpened, RecordPtr, 77));

        bus.Raise(new GameEvent(GameEventId.CampaignOpened, AppState.LoadCampaign, AppState.TownVisitStart));

        Assert.Equal(((int)GameEventId.CampaignOpened, (int)AppState.LoadCampaign, (int)AppState.TownVisitStart, (nint)77), s_got);
    }

    /// <summary>`log` writes a line tagged with the mod name. A null text is ignored.</summary>
    [Fact]
    public void Host_Log_WritesTaggedLine()
    {
        var host = HostApi.Create(new EventBus(), () => 0);
        var mod = ModRegistry.Add("testmod");
        var text = Encoding.UTF8.GetBytes("hello from native\0");

        fixed (byte* p = text) host->Log(mod, 1, p);
        host->Log(mod, 0, null);

        Assert.Contains("[testmod] WARN hello from native", _log.Text);
        Assert.Single(_log.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>`get_state` is -1 while the hook is off, and also if the getter throws.</summary>
    [Fact]
    public void Host_GetState_MinusOneWhenHookOff()
    {
        Assert.Equal(-1, HostApi.Create(new EventBus(), () => -1)->GetState());
        Assert.Equal(-1, HostApi.Create(new EventBus(), () => throw new InvalidOperationException())->GetState());
        Assert.Equal(18, HostApi.Create(new EventBus(), () => 18)->GetState());
    }

    /// <summary>The table says its size and version 1.</summary>
    [Fact]
    public void Host_HasSizeAndVersion()
    {
        var host = HostApi.Create(new EventBus(), () => 0);

        Assert.Equal((uint)sizeof(DDLibHost), host->Size);
        Assert.Equal(1u, host->Version);
    }
}
