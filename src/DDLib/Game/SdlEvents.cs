using System.Runtime.InteropServices;
using System.Text;

namespace DDLib.Game;

/// <summary>An `SDL_Event` union, with the SDL 2.30 field offsets for the event kinds DDLib pushes.</summary>
[StructLayout(LayoutKind.Explicit, Size = 56)]
public unsafe struct SdlEvent
{
    /// <summary>Event type.</summary>
    [FieldOffset(0)] public uint Type;

    /// <summary>Milliseconds since SDL start. SDL fills it in on push.</summary>
    [FieldOffset(4)] public uint Timestamp;

    /// <summary>Window the event is for.</summary>
    [FieldOffset(8)] public uint WindowId;

    /// <summary>Mouse id, 0 for a real mouse.</summary>
    [FieldOffset(12)] public uint Which;

    /// <summary>Window event: what happened, like `SdlEvents.WindowFocusGained`.</summary>
    [FieldOffset(12)] public byte WindowEvent;

    /// <summary>Mouse motion: buttons held.</summary>
    [FieldOffset(16)] public uint State;

    /// <summary>Mouse button: which button.</summary>
    [FieldOffset(16)] public byte Button;

    /// <summary>Mouse button: 1 pressed, 0 released.</summary>
    [FieldOffset(17)] public byte ButtonState;

    /// <summary>Mouse button: click count.</summary>
    [FieldOffset(18)] public byte Clicks;

    /// <summary>Mouse x in window points.</summary>
    [FieldOffset(20)] public int X;

    /// <summary>Mouse y in window points.</summary>
    [FieldOffset(24)] public int Y;

    /// <summary>Mouse motion: x change.</summary>
    [FieldOffset(28)] public int XRel;

    /// <summary>Mouse motion: y change.</summary>
    [FieldOffset(32)] public int YRel;

    /// <summary>Key: 1 pressed, 0 released.</summary>
    [FieldOffset(12)] public byte KeyState;

    /// <summary>Key: non-zero for a key repeat.</summary>
    [FieldOffset(13)] public byte Repeat;

    /// <summary>Key: physical scancode.</summary>
    [FieldOffset(16)] public int Scancode;

    /// <summary>Key: virtual key code.</summary>
    [FieldOffset(20)] public int Sym;

    /// <summary>Key: modifier keys held.</summary>
    [FieldOffset(24)] public ushort Mod;

    /// <summary>Text input: NUL-terminated UTF-8.</summary>
    [FieldOffset(12)] public fixed byte Text[32];
}

/// <summary>Builds the SDL events for focus, a click, a key press or typed text.</summary>
public static class SdlEvents
{
    /// <summary>`SDL_WINDOWEVENT`.</summary>
    public const uint WindowEventType = 0x200;

    /// <summary>`SDL_WINDOWEVENT_ENTER`: the mouse entered the window.</summary>
    public const byte WindowEnter = 10;

    /// <summary>`SDL_WINDOWEVENT_FOCUS_GAINED`: the window got keyboard focus.</summary>
    public const byte WindowFocusGained = 12;

    /// <summary>`SDL_KEYDOWN`.</summary>
    public const uint KeyDown = 0x300;

    /// <summary>`SDL_KEYUP`.</summary>
    public const uint KeyUp = 0x301;

    /// <summary>`SDL_TEXTINPUT`.</summary>
    public const uint TextInput = 0x303;

    /// <summary>`SDL_MOUSEMOTION`.</summary>
    public const uint MouseMotion = 0x400;

    /// <summary>`SDL_MOUSEBUTTONDOWN`.</summary>
    public const uint MouseButtonDown = 0x401;

    /// <summary>`SDL_MOUSEBUTTONUP`.</summary>
    public const uint MouseButtonUp = 0x402;

    /// <summary>`SDL_BUTTON_LEFT`.</summary>
    public const byte ButtonLeft = 1;

    /// <summary>`SDL_BUTTON_RIGHT`.</summary>
    public const byte ButtonRight = 3;

    /// <summary>Most text bytes one event holds, leaving room for the NUL.</summary>
    private const int MaxTextBytes = 31;

    /// <summary>Tells the game the mouse is over its window and it has focus. The game ignores input while it thinks another app has focus.</summary>
    /// <param name="window">SDL window id.</param>
    /// <returns>A mouse-enter then a focus-gained event.</returns>
    public static IReadOnlyList<SdlEvent> Focus(uint window) =>
    [
        new SdlEvent { Type = WindowEventType, WindowId = window, WindowEvent = WindowEnter },
        new SdlEvent { Type = WindowEventType, WindowId = window, WindowEvent = WindowFocusGained },
    ];

    /// <summary>A click: move to the point, press a frame later, release two frames after that. The move is sent again right before the press and the release.</summary>
    /// <param name="window">SDL window id.</param>
    /// <param name="x">X in window points.</param>
    /// <param name="y">Y in window points.</param>
    /// <param name="button">`ButtonLeft` or `ButtonRight`.</param>
    /// <returns>Each event with the frame, counted from now, to push it on.</returns>
    public static IReadOnlyList<(int Frame, SdlEvent Ev)> Click(uint window, int x, int y, byte button)
    {
        var move = new SdlEvent { Type = MouseMotion, WindowId = window, X = x, Y = y };
        var down = new SdlEvent { Type = MouseButtonDown, WindowId = window, Button = button, ButtonState = 1, Clicks = 1, X = x, Y = y };
        var up = down with { Type = MouseButtonUp, ButtonState = 0 };
        return [(0, move), (1, move), (1, down), (3, move), (3, up)];
    }

    /// <summary>A key press: down now, up two frames later.</summary>
    /// <param name="window">SDL window id.</param>
    /// <param name="scancode">SDL scancode.</param>
    /// <param name="sym">SDL key code.</param>
    /// <returns>Each event with the frame, counted from now, to push it on.</returns>
    public static IReadOnlyList<(int Frame, SdlEvent Ev)> Key(uint window, int scancode, int sym)
    {
        var down = new SdlEvent { Type = KeyDown, WindowId = window, KeyState = 1, Scancode = scancode, Sym = sym };
        return [(0, down), (2, down with { Type = KeyUp, KeyState = 0 })];
    }

    /// <summary>Text input events for a string, split so no character is cut in half.</summary>
    /// <param name="window">SDL window id.</param>
    /// <param name="text">The text.</param>
    /// <returns>One event per chunk of at most 31 UTF-8 bytes.</returns>
    public static unsafe IReadOnlyList<SdlEvent> Text(uint window, string text)
    {
        var events = new List<SdlEvent>();
        var chunk = new List<byte>(MaxTextBytes);
        Span<byte> rune = stackalloc byte[4];
        foreach (var r in text.EnumerateRunes())
        {
            var n = r.EncodeToUtf8(rune);
            if (chunk.Count + n > MaxTextBytes) Flush();
            chunk.AddRange(rune[..n]);
        }
        if (chunk.Count > 0) Flush();
        return events;

        void Flush()
        {
            var ev = new SdlEvent { Type = TextInput, WindowId = window };
            for (var i = 0; i < chunk.Count; i++) ev.Text[i] = chunk[i];
            events.Add(ev);
            chunk.Clear();
        }
    }

    /// <summary>Converts frame pixels to window points. They differ when the drawable is HiDPI.</summary>
    /// <param name="px">X in frame pixels.</param>
    /// <param name="py">Y in frame pixels.</param>
    /// <param name="drawW">Drawable width in pixels.</param>
    /// <param name="drawH">Drawable height in pixels.</param>
    /// <param name="winW">Window width in points.</param>
    /// <param name="winH">Window height in points.</param>
    /// <returns>The point in window coordinates.</returns>
    public static (int X, int Y) ToWindow(int px, int py, int drawW, int drawH, int winW, int winH) => (px * winW / drawW, py * winH / drawH);
}
