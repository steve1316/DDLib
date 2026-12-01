using System.Runtime.InteropServices;
using System.Text;
using DDLib.Game;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for the SDL events DDLib pushes into the game.</summary>
public sealed unsafe class SdlEventsTests
{
    /// <summary>Reads the NUL-terminated text of a text input event.</summary>
    /// <param name="ev">The event.</param>
    /// <returns>The text.</returns>
    private static string TextOf(SdlEvent ev)
    {
        var bytes = new ReadOnlySpan<byte>(ev.Text, 32);
        var end = bytes.IndexOf((byte)0);
        Assert.True(end >= 0, "text has no NUL");
        return new UTF8Encoding(false, true).GetString(bytes[..end]);
    }

    /// <summary>The event union is 56 bytes, like SDL 2.30.</summary>
    [Fact]
    public void SdlEvent_Is56Bytes()
    {
        Assert.Equal(56, Marshal.SizeOf<SdlEvent>());
    }

    /// <summary>Every field sits at its SDL 2.30 offset.</summary>
    [Fact]
    public void Offsets_MatchSdl230()
    {
        var expected = new Dictionary<string, int>
        {
            ["Type"] = 0, ["Timestamp"] = 4, ["WindowId"] = 8, ["Which"] = 12, ["State"] = 16, ["X"] = 20, ["Y"] = 24, ["XRel"] = 28, ["YRel"] = 32,
            ["Button"] = 16, ["ButtonState"] = 17, ["Clicks"] = 18, ["WindowEvent"] = 12, ["KeyState"] = 12, ["Repeat"] = 13, ["Scancode"] = 16, ["Sym"] = 20, ["Mod"] = 24, ["Text"] = 12,
        };

        foreach (var (field, offset) in expected) Assert.True(offset == (int)Marshal.OffsetOf<SdlEvent>(field), $"{field} at {Marshal.OffsetOf<SdlEvent>(field)}, want {offset}");
    }

    /// <summary>A click moves on frame 0, presses on frame 1 and releases on frame 3. It moves again right before the press and the release, so a real mouse move in between cannot shift it.</summary>
    [Fact]
    public void Click_IsMotionDownUpOnFrames013()
    {
        var evs = SdlEvents.Click(7, 640, 360, SdlEvents.ButtonRight);

        Assert.Equal([0, 1, 1, 3, 3], evs.Select(e => e.Frame));
        Assert.Equal([SdlEvents.MouseMotion, SdlEvents.MouseMotion, SdlEvents.MouseButtonDown, SdlEvents.MouseMotion, SdlEvents.MouseButtonUp], evs.Select(e => e.Ev.Type));
        Assert.All(evs, e => Assert.Equal((7u, 640, 360), (e.Ev.WindowId, e.Ev.X, e.Ev.Y)));
        Assert.Equal((SdlEvents.ButtonRight, (byte)1, (byte)1), (evs[2].Ev.Button, evs[2].Ev.ButtonState, evs[2].Ev.Clicks));
        Assert.Equal((SdlEvents.ButtonRight, (byte)0, (byte)1), (evs[4].Ev.Button, evs[4].Ev.ButtonState, evs[4].Ev.Clicks));
    }

    /// <summary>Focus is a mouse-enter then a focus-gained window event, so the game takes input while another app has focus.</summary>
    [Fact]
    public void Focus_IsEnterThenFocusGained()
    {
        var evs = SdlEvents.Focus(7);

        Assert.All(evs, e => Assert.Equal((SdlEvents.WindowEventType, 7u), (e.Type, e.WindowId)));
        Assert.Equal([SdlEvents.WindowEnter, SdlEvents.WindowFocusGained], evs.Select(e => e.WindowEvent));
    }

    /// <summary>A key is a press on frame 0 and a release on frame 2.</summary>
    [Fact]
    public void Key_IsDownUpOnFrames02()
    {
        var evs = SdlEvents.Key(7, 41, 27);

        Assert.Equal([0, 2], evs.Select(e => e.Frame));
        Assert.Equal([SdlEvents.KeyDown, SdlEvents.KeyUp], evs.Select(e => e.Ev.Type));
        Assert.All(evs, e => Assert.Equal((7u, 41, 27, (byte)0), (e.Ev.WindowId, e.Ev.Scancode, e.Ev.Sym, e.Ev.Repeat)));
        Assert.Equal([(byte)1, (byte)0], evs.Select(e => e.Ev.KeyState));
    }

    /// <summary>Long text splits into chunks of at most 31 bytes, never inside a character.</summary>
    [Fact]
    public void Text_SplitsAt31BytesOnCharBoundary()
    {
        var text = new string('e', 30) + "\u00e9\u00e9" + new string('e', 40);

        var evs = SdlEvents.Text(7, text);

        Assert.True(evs.Count > 1);
        Assert.All(evs, e => Assert.Equal((SdlEvents.TextInput, 7u), (e.Type, e.WindowId)));
        Assert.All(evs, e => Assert.True(Encoding.UTF8.GetByteCount(TextOf(e)) <= 31));
        Assert.Equal(text, string.Concat(evs.Select(TextOf)));
    }

    /// <summary>Frame pixels scale down to window points on a HiDPI drawable.</summary>
    [Fact]
    public void ToWindow_ScalesHiDpi()
    {
        Assert.Equal((640, 360), SdlEvents.ToWindow(1280, 720, 2560, 1440, 1280, 720));
    }
}
