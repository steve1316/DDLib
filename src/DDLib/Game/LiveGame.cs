using System.Runtime.InteropServices;
using System.Text;
using DDLib.Dev;

namespace DDLib.Game;

/// <summary>The real game, for dev commands. Every member runs on the game thread.</summary>
/// <param name="state">Current app state.</param>
/// <param name="tracker">Campaign tracker, for the campaign flag.</param>
/// <param name="api">The game API.</param>
/// <param name="mod">Mod handle the dev pipe writes as.</param>
public sealed unsafe class LiveGame(Func<AppState> state, CampaignTracker tracker, GameApi api, nint mod) : IGameControl
{
    /// <summary>`GL_PACK_ALIGNMENT`.</summary>
    private const int GlPackAlignment = 0x0D05;

    /// <summary>`GL_READ_BUFFER`.</summary>
    private const int GlReadBufferQuery = 0x0C02;

    /// <summary>`GL_BACK`.</summary>
    private const int GlBack = 0x0405;

    /// <summary>`GL_RGBA`.</summary>
    private const int GlRgba = 0x1908;

    /// <summary>`GL_UNSIGNED_BYTE`.</summary>
    private const int GlUnsignedByte = 0x1401;

    /// <summary>`GL_READ_FRAMEBUFFER`.</summary>
    private const int GlReadFramebuffer = 0x8CA8;

    /// <summary>`GL_READ_FRAMEBUFFER_BINDING`.</summary>
    private const int GlReadFramebufferBinding = 0x8CAA;

    /// <summary>`GL_PIXEL_PACK_BUFFER`.</summary>
    private const int GlPixelPackBuffer = 0x88EB;

    /// <summary>`GL_PIXEL_PACK_BUFFER_BINDING`.</summary>
    private const int GlPixelPackBufferBinding = 0x88ED;

    /// <summary>Pack settings a screenshot needs at fixed values, with that value: `GL_PACK_ROW_LENGTH`, `GL_PACK_SKIP_ROWS`, `GL_PACK_SKIP_PIXELS` and `GL_PACK_ALIGNMENT`.</summary>
    private static readonly (int Name, int Value)[] PackSettings = [(0x0D02, 0), (0x0D03, 0), (0x0D04, 0), (GlPackAlignment, 1)];

    /// <summary>`SDL_GL_GetProcAddress`.</summary>
    private readonly delegate* unmanaged<byte*, nint> _glGetProcAddress = (delegate* unmanaged<byte*, nint>)Export("SDL2.dll", "SDL_GL_GetProcAddress");

    /// <summary>`glBindFramebuffer`, looked up on the first screenshot because it needs the game's GL context. 0 if the driver lacks it.</summary>
    private delegate* unmanaged<int, uint, void> _glBindFramebuffer;

    /// <summary>`glBindBuffer`, looked up with `_glBindFramebuffer`. 0 if the driver lacks it.</summary>
    private delegate* unmanaged<int, uint, void> _glBindBuffer;

    /// <summary>True once the GL extension functions were looked up.</summary>
    private bool _glLooked;

    /// <summary>`SDL_PushEvent`.</summary>
    private readonly delegate* unmanaged<SdlEvent*, int> _pushEvent = (delegate* unmanaged<SdlEvent*, int>)Export("SDL2.dll", "SDL_PushEvent");

    /// <summary>`SDL_GetWindowID`.</summary>
    private readonly delegate* unmanaged<nint, uint> _getWindowId = (delegate* unmanaged<nint, uint>)Export("SDL2.dll", "SDL_GetWindowID");

    /// <summary>`SDL_GetWindowSize`.</summary>
    private readonly delegate* unmanaged<nint, int*, int*, void> _getWindowSize = (delegate* unmanaged<nint, int*, int*, void>)Export("SDL2.dll", "SDL_GetWindowSize");

    /// <summary>`SDL_GL_GetDrawableSize`.</summary>
    private readonly delegate* unmanaged<nint, int*, int*, void> _getDrawableSize = (delegate* unmanaged<nint, int*, int*, void>)Export("SDL2.dll", "SDL_GL_GetDrawableSize");

    /// <summary>`SDL_GetScancodeFromName`.</summary>
    private readonly delegate* unmanaged<byte*, int> _scancodeFromName = (delegate* unmanaged<byte*, int>)Export("SDL2.dll", "SDL_GetScancodeFromName");

    /// <summary>`SDL_GetKeyFromScancode`.</summary>
    private readonly delegate* unmanaged<int, int> _keyFromScancode = (delegate* unmanaged<int, int>)Export("SDL2.dll", "SDL_GetKeyFromScancode");

    /// <summary>`glGetIntegerv`.</summary>
    private readonly delegate* unmanaged<int, int*, void> _glGetIntegerv = (delegate* unmanaged<int, int*, void>)Export("opengl32.dll", "glGetIntegerv");

    /// <summary>`glPixelStorei`.</summary>
    private readonly delegate* unmanaged<int, int, void> _glPixelStorei = (delegate* unmanaged<int, int, void>)Export("opengl32.dll", "glPixelStorei");

    /// <summary>`glReadBuffer`.</summary>
    private readonly delegate* unmanaged<int, void> _glReadBuffer = (delegate* unmanaged<int, void>)Export("opengl32.dll", "glReadBuffer");

    /// <summary>`glReadPixels`.</summary>
    private readonly delegate* unmanaged<int, int, int, int, int, int, void*, void> _glReadPixels =
        (delegate* unmanaged<int, int, int, int, int, int, void*, void>)Export("opengl32.dll", "glReadPixels");

    /// <summary>Events waiting for their frame.</summary>
    private readonly List<(long Frame, SdlEvent Ev)> _pending = [];

    /// <summary>Frames seen so far.</summary>
    private long _frame;

    /// <summary>The SDL window from the last frame.</summary>
    private nint _window;

    /// <inheritdoc/>
    public AppState State => state();

    /// <inheritdoc/>
    public bool InCampaign => tracker.InCampaign;

    /// <inheritdoc/>
    public (int W, int H) FrameSize => Size(_getDrawableSize);

    /// <summary>Win32 `GetModuleHandleW`.</summary>
    /// <param name="name">Module name.</param>
    /// <returns>The module handle, or 0 if it is not loaded.</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string name);

    /// <summary>Finds an export of a DLL the game already loaded.</summary>
    /// <param name="dll">The DLL.</param>
    /// <param name="name">The export.</param>
    /// <returns>Its address.</returns>
    /// <exception cref="EntryPointNotFoundException">If the DLL is not loaded or has no such export.</exception>
    private static nint Export(string dll, string name)
    {
        var module = GetModuleHandleW(dll);
        if (module == 0 || !NativeLibrary.TryGetExport(module, name, out var address)) throw new EntryPointNotFoundException($"{dll}!{name} not found");
        return address;
    }

    /// <summary>Asks SDL for a size of the game window. Only dev commands need sizes, so they are read on demand, not every frame.</summary>
    /// <param name="get">`SDL_GetWindowSize` for points, or `SDL_GL_GetDrawableSize` for pixels.</param>
    /// <returns>The size, or 0x0 before the first frame.</returns>
    private (int W, int H) Size(delegate* unmanaged<nint, int*, int*, void> get)
    {
        int w = 0, h = 0;
        if (_window != 0) get(_window, &w, &h);
        return (w, h);
    }

    /// <summary>Runs first each frame. Notes the window, and pushes the events due this frame.</summary>
    /// <param name="window">The SDL window.</param>
    public void Tick(nint window)
    {
        _frame++;
        _window = window;

        for (var i = 0; i < _pending.Count;)
        {
            if (_pending[i].Frame > _frame)
            {
                i++;
                continue;
            }
            var ev = _pending[i].Ev;
            _pushEvent(&ev);
            _pending.RemoveAt(i);
        }
    }

    /// <summary>Queues input to push on later frames, after focus events so the game takes it while another app has focus.</summary>
    /// <param name="events">Each event with its frame offset. Offset 0 is the next frame.</param>
    private void Schedule(IEnumerable<(int Frame, SdlEvent Ev)> events)
    {
        foreach (var ev in SdlEvents.Focus(_getWindowId(_window))) _pending.Add((_frame + 1, ev));
        foreach (var (frame, ev) in events) _pending.Add((_frame + 1 + frame, ev));
    }

    /// <inheritdoc/>
    public string Screenshot(int scale, out int w, out int h)
    {
        var (fw, fh) = FrameSize;
        var pixels = new byte[fw * fh * 4];
        if (!_glLooked)
        {
            fixed (byte* name = "glBindFramebuffer\0"u8) _glBindFramebuffer = (delegate* unmanaged<int, uint, void>)_glGetProcAddress(name);
            fixed (byte* name = "glBindBuffer\0"u8) _glBindBuffer = (delegate* unmanaged<int, uint, void>)_glGetProcAddress(name);
            _glLooked = true;
        }

        // In town the game leaves its own offscreen framebuffer bound for reading. Read the window's back buffer instead.
        int oldRead, oldFbo = 0, oldPbo = 0;
        if (_glBindFramebuffer != null)
        {
            _glGetIntegerv(GlReadFramebufferBinding, &oldFbo);
            _glBindFramebuffer(GlReadFramebuffer, 0);
        }

        // A bound pack buffer or a row length would send the pixels somewhere other than our array, so unbind and reset them for the read.
        if (_glBindBuffer != null)
        {
            _glGetIntegerv(GlPixelPackBufferBinding, &oldPbo);
            _glBindBuffer(GlPixelPackBuffer, 0);
        }
        var oldPack = stackalloc int[PackSettings.Length];
        for (var i = 0; i < PackSettings.Length; i++)
        {
            _glGetIntegerv(PackSettings[i].Name, &oldPack[i]);
            _glPixelStorei(PackSettings[i].Name, PackSettings[i].Value);
        }

        _glGetIntegerv(GlReadBufferQuery, &oldRead);
        _glReadBuffer(GlBack);
        fixed (byte* p = pixels) _glReadPixels(0, 0, fw, fh, GlRgba, GlUnsignedByte, p);
        _glReadBuffer(oldRead);

        // Put everything back the way the game left it.
        for (var i = 0; i < PackSettings.Length; i++) _glPixelStorei(PackSettings[i].Name, oldPack[i]);
        if (_glBindBuffer != null) _glBindBuffer(GlPixelPackBuffer, (uint)oldPbo);
        if (_glBindFramebuffer != null) _glBindFramebuffer(GlReadFramebuffer, (uint)oldFbo);

        var png = Png.FromGl(pixels, fw, fh, scale, out w, out h);
        var dir = Path.Combine(Path.GetTempPath(), "ddlib");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "shot.png");
        File.WriteAllBytes(path, png);
        return path;
    }

    /// <inheritdoc/>
    public void Click(int x, int y, byte button)
    {
        var (fw, fh) = FrameSize;
        var (ww, wh) = Size(_getWindowSize);
        var (wx, wy) = SdlEvents.ToWindow(x, y, fw, fh, ww, wh);
        Schedule(SdlEvents.Click(_getWindowId(_window), wx, wy, button));
    }

    /// <inheritdoc/>
    public bool Key(string name)
    {
        var utf8 = Encoding.UTF8.GetBytes(name + "\0");
        int scancode;
        fixed (byte* p = utf8) scancode = _scancodeFromName(p);
        if (scancode == 0) return false;
        Schedule(SdlEvents.Key(_getWindowId(_window), scancode, _keyFromScancode(scancode)));
        return true;
    }

    /// <inheritdoc/>
    public void Text(string text) => Schedule(SdlEvents.Text(_getWindowId(_window), text).Select((ev, i) => (i, ev)));

    /// <inheritdoc/>
    public IReadOnlyList<string> RuleKeys { get; } = [.. api.Rules.Keys.Select(k => k.Key)];

    /// <inheritdoc/>
    public (uint Game, uint Result)? Roster => RosterHook.On ? (RosterHook.LastGame, RosterHook.LastResult) : null;

    /// <inheritdoc/>
    public ValueStatus GetRule(string name, out double value) => api.Rules.TryGet(name, out value);

    /// <inheritdoc/>
    public ValueStatus SetRule(string name, double value) => api.Rules.Set(mod, name, value);

    /// <inheritdoc/>
    public ValueStatus ResetRule(string name) => api.Rules.Reset(name);

    /// <inheritdoc/>
    public ValueStatus GetItem(string type, string id, out int limit) => api.Items.TryGet(type, id, out limit);

    /// <inheritdoc/>
    public ValueStatus SetItem(string type, string id, int limit) => api.Items.Set(mod, type, id, limit);

    /// <inheritdoc/>
    public ValueStatus ResetItem(string type, string id) => api.Items.Reset(type, id);

    /// <inheritdoc/>
    public IReadOnlyList<(string Type, string Id, int Limit)> Items() => api.Items.List();

    /// <inheritdoc/>
    public ValueStatus SetRosterBonus(int bonus)
    {
        return api.SetRosterBonus(mod, bonus);
    }
}
