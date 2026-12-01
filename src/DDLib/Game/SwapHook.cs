using System.Runtime.InteropServices;
using DDLib.Hooks;

namespace DDLib.Game;

/// <summary>Hooks the game's `SDL_GL_SwapWindow` call, so DDLib runs code on the game thread once per frame, just before the frame is shown.</summary>
public static unsafe class SwapHook
{
    /// <summary>The real `SDL_GL_SwapWindow`, or 0 before install.</summary>
    private static nint s_orig;

    /// <summary>Runs each frame with the SDL window.</summary>
    private static Action<nint>? s_perFrame;

    /// <summary>True once `perFrame` threw and the error was logged. Later throws are not logged, so the log does not fill up at 60 lines a second.</summary>
    private static bool s_warned;

    /// <summary>Win32 `GetModuleHandleW`.</summary>
    /// <param name="name">Module name.</param>
    /// <returns>The module handle, or 0 if it is not loaded.</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string name);

    /// <summary>Installs the hook. Logs why if it cannot.</summary>
    /// <param name="img">The game image.</param>
    /// <param name="perFrame">Runs on the game thread each frame, before the swap. Gets the SDL window.</param>
    /// <returns>True if the hook is on.</returns>
    public static bool Install(GameImage img, Action<nint> perFrame)
    {
        if (s_perFrame != null) return true;
        var sdl = GetModuleHandleW("SDL2.dll");
        if (sdl == 0 || !NativeLibrary.TryGetExport(sdl, "SDL_GL_SwapWindow", out var real))
        {
            Log.Error("swap hook not installed: SDL2.dll or SDL_GL_SwapWindow not found");
            return false;
        }
        var slot = ImportPatch.FindSlot(img.Base, "SDL2.dll", "SDL_GL_SwapWindow");
        if (slot == 0)
        {
            Log.Error("swap hook not installed: the game does not import SDL_GL_SwapWindow");
            return false;
        }

        // Set these first. The game thread may call the detour as soon as the slot changes.
        s_orig = real;
        s_perFrame = perFrame;
        if (ImportPatch.Swap(slot, real, (nint)(delegate* unmanaged<nint, void>)&SwapDetour) == 0)
        {
            s_perFrame = null;
            Log.Error("swap hook not installed: the import slot does not hold the real SDL_GL_SwapWindow");
            return false;
        }
        Log.Info("swap hook installed");
        return true;
    }

    /// <summary>Runs in place of `SDL_GL_SwapWindow`. Runs the per-frame code, then the real swap.</summary>
    /// <param name="window">The SDL window.</param>
    [UnmanagedCallersOnly]
    private static void SwapDetour(nint window)
    {
        try
        {
            s_perFrame?.Invoke(window);
        }
        catch (Exception ex)
        {
            if (!s_warned) Log.Error($"per-frame code threw {ex.GetType().Name}: {ex.Message}");
            s_warned = true;
        }
        ((delegate* unmanaged<nint, void>)s_orig)(window);
    }
}
