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

    /// <summary>Calls `rule_set` with a key.</summary>
    /// <param name="host">The table.</param>
    /// <param name="mod">Mod handle.</param>
    /// <param name="key">Rule key.</param>
    /// <param name="value">New value.</param>
    /// <returns>The status.</returns>
    private static ValueStatus RuleSet(DDLibHost* host, nint mod, string key, double value)
    {
        var bytes = Encoding.UTF8.GetBytes(key + "\0");
        fixed (byte* k = bytes) return (ValueStatus)host->RuleSet(mod, k, value);
    }

    /// <summary>The v2 table says its size and version 2, and fills every v2 field.</summary>
    [Fact]
    public void V2_FieldsSet_VersionTwo()
    {
        using var game = new FakeGame();
        var host = HostApi.Create(new EventBus(), () => 0, game.Api);

        Assert.Equal((uint)sizeof(DDLibHost), host->Size);
        Assert.Equal(2u, host->Version);
        Assert.True(host->RuleCount != null && host->RuleInfo != null && host->RuleGet != null && host->RuleSet != null && host->RuleReset != null);
        Assert.True(host->ItemList != null && host->ItemGet != null && host->ItemSet != null && host->ItemReset != null);
        Assert.True(host->RosterSetBonus != null && host->RosterSetCap != null && host->RosterGet != null);
        Assert.Equal(2, host->RuleCount());
    }

    /// <summary>A handle that is not a mod is refused and nothing is written.</summary>
    [Fact]
    public void RuleSet_UnknownMod_IsUnknown()
    {
        using var game = new FakeGame();
        var host = HostApi.Create(new EventBus(), () => 0, game.Api);

        Assert.Equal(ValueStatus.Unknown, RuleSet(host, 0, "f", 2));
        Assert.Equal(1.5f, *(float*)(game.RulesMem + 0x10));
    }

    /// <summary>A call from a thread other than the game's is refused and nothing is written.</summary>
    [Fact]
    public void RuleSet_OffThread_IsWrongThread()
    {
        using var game = new FakeGame();
        var host = HostApi.Create(new EventBus(), () => 0, game.Api);
        var mod = ModRegistry.Add("threadmod");
        var got = ValueStatus.Ok;

        var t = new Thread(() => got = RuleSet(host, mod, "f", 2));
        t.Start();
        t.Join();

        Assert.Equal(ValueStatus.WrongThread, got);
        Assert.Equal(1.5f, *(float*)(game.RulesMem + 0x10));
        Assert.Equal(ValueStatus.Ok, RuleSet(host, mod, "f", 2));
    }

    /// <summary>Without a game API every v2 call is off.</summary>
    [Fact]
    public void NoApi_IsOff()
    {
        var host = HostApi.Create(new EventBus(), () => 0);

        Assert.Equal(0, host->RuleCount());
        Assert.Equal(ValueStatus.Off, RuleSet(host, ModRegistry.Add("noapimod"), "f", 2));
    }

    /// <summary>`item_list` writes nothing when the buffer is too small, and returns the bytes it needs.</summary>
    [Fact]
    public void ItemList_SmallBuffer_WritesNothing()
    {
        using var game = new FakeGame();
        var host = HostApi.Create(new EventBus(), () => 0, game.Api);
        const string expected = "provision\t\t12\nsupply\tshovel\t4\n";
        var need = host->ItemList(null, 0);
        var buf = new byte[need];

        Assert.Equal(expected.Length, need);
        fixed (byte* p = buf)
        {
            Assert.Equal(need, host->ItemList(p, need - 1));
            Assert.All(buf, b => Assert.Equal(0, b));
            Assert.Equal(need, host->ItemList(p, need));
        }
        Assert.Equal(expected, Encoding.UTF8.GetString(buf));
    }

    /// <summary>Roster writes need a loaded campaign, like rules and items.</summary>
    [Fact]
    public void RosterSet_NoCampaign_IsNoCampaign()
    {
        using var game = new FakeGame { InCampaign = false };
        var host = HostApi.Create(new EventBus(), () => 0, game.Api);

        Assert.Equal(ValueStatus.NoCampaign, (ValueStatus)host->RosterSetBonus(ModRegistry.Add("rostermod"), 2));
        Assert.Equal(10u, game.Api.Roster.Apply(10));
    }

    /// <summary>Without the roster hook nothing reads the slots, so roster writes are off.</summary>
    [Fact]
    public void RosterSet_HookOff_IsOff()
    {
        using var game = new FakeGame();
        game.Api.Roster.Hooked = false;
        var host = HostApi.Create(new EventBus(), () => 0, game.Api);
        var mod = ModRegistry.Add("rosteroff");

        Assert.Equal(ValueStatus.Off, (ValueStatus)host->RosterSetBonus(mod, 2));
        Assert.Equal(ValueStatus.Off, (ValueStatus)host->RosterSetCap(mod, 20));
        Assert.Equal(10u, game.Api.Roster.Apply(10));
    }
}
