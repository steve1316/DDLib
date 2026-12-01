using System.Runtime.InteropServices;
using DDLib.Game;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the object that ties the game values together.</summary>
public sealed unsafe class GameApiTests : IDisposable
{
    /// <summary>A stand-in value, 7 at the start.</summary>
    private readonly int* _mem = (int*)NativeMemory.AllocZeroed(4);

    /// <summary>Sets the value.</summary>
    public GameApiTests() => *_mem = 7;

    /// <summary>Frees the value.</summary>
    public void Dispose() => NativeMemory.Free(_mem);

    /// <summary>Makes an API on this thread, with nothing on but the store and the roster.</summary>
    /// <param name="values">The store.</param>
    /// <param name="roster">The roster slots.</param>
    /// <returns>The API.</returns>
    private static GameApi Make(GameValues values, RosterSlots roster) =>
        new(new Rules(0, [], new HashSet<string>(), values, () => false), new Items(0, false, values, () => false), roster, values, Environment.CurrentManagedThreadId, () => false);

    /// <summary>Before the campaign closes, every value is restored and every roster slot dropped.</summary>
    [Fact]
    public void BeforeUpdate_Closing_RestoresAndClearsRoster()
    {
        var values = new GameValues();
        var roster = new RosterSlots();
        var api = Make(values, roster);
        values.Write(ModRegistry.Add("x"), "v", (nint)_mem, BitConverter.GetBytes(9));
        roster.SetBonus(1, 3);

        api.BeforeUpdate(true);

        Assert.Equal(7, *_mem);
        Assert.Equal(10u, roster.Apply(10));
    }

    /// <summary>A restore that throws still drops the roster slots.</summary>
    [Fact]
    public void BeforeUpdate_RestoreThrows_StillClearsRoster()
    {
        var values = new GameValues();
        var roster = new RosterSlots();
        var api = Make(values, roster);
        values.Write(ModRegistry.Add("x2"), "v", (nint)_mem, BitConverter.GetBytes(9), () => throw new InvalidOperationException("boom"));
        roster.SetBonus(1, 3);

        Assert.Throws<InvalidOperationException>(() => api.BeforeUpdate(true));
        Assert.Equal(10u, roster.Apply(10));
    }

    /// <summary>An update that does not close the campaign changes nothing.</summary>
    [Fact]
    public void BeforeUpdate_NotClosing_ChangesNothing()
    {
        var values = new GameValues();
        var roster = new RosterSlots();
        var api = Make(values, roster);
        values.Write(ModRegistry.Add("y"), "v", (nint)_mem, BitConverter.GetBytes(9));
        roster.SetBonus(1, 3);

        api.BeforeUpdate(false);

        Assert.Equal(9, *_mem);
        Assert.Equal(13u, roster.Apply(10));
    }

    /// <summary>Only the thread given as the game thread counts as it.</summary>
    [Fact]
    public void OnGameThread_OnlyThatThread()
    {
        var api = Make(new GameValues(), new RosterSlots());
        Assert.True(api.OnGameThread);
        var other = true;
        var t = new Thread(() => other = api.OnGameThread);
        t.Start();
        t.Join();
        Assert.False(other);
    }

    /// <summary>The thread that runs game updates becomes the game thread, since DDLib may start on another one.</summary>
    [Fact]
    public void BeforeUpdate_BindsCallingThread()
    {
        var api = Make(new GameValues(), new RosterSlots());
        var t = new Thread(() => api.BeforeUpdate(false));
        t.Start();
        t.Join();
        Assert.False(api.OnGameThread);
    }
}
