using System.Runtime.InteropServices;
using DDLib.Hooks;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for finding and swapping import table slots.</summary>
public sealed unsafe class ImportPatchTests
{
    /// <summary>The game exe on this machine.</summary>
    private const string GameExe = @"F:\SteamLibrary\steamapps\common\DarkestDungeon\_windows\win64\Darkest.exe";

    /// <summary>Maps the file as an image without running it.</summary>
    private const uint LoadLibraryAsImageResource = 0x20;

    /// <summary>Win32 `LoadLibraryExW`.</summary>
    /// <param name="path">File to map.</param>
    /// <param name="file">Must be 0.</param>
    /// <param name="flags">Load flags.</param>
    /// <returns>The module handle, with flag bits in the low 2 bits.</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadLibraryExW(string path, nint file, uint flags);

    /// <summary>Win32 `FreeLibrary`.</summary>
    /// <param name="module">The handle from `LoadLibraryExW`.</param>
    /// <returns>True on success.</returns>
    [DllImport("kernel32.dll")]
    private static extern bool FreeLibrary(nint module);

    /// <summary>The game imports `SDL_GL_SwapWindow` from SDL2, and an unknown function has no slot.</summary>
    [Fact]
    public void FindSlot_GameExe_FindsSdlSwap()
    {
        if (!File.Exists(GameExe)) return;
        var handle = LoadLibraryExW(GameExe, 0, LoadLibraryAsImageResource);
        Assert.NotEqual(0, handle);
        try
        {
            var module = handle & ~(nint)3;

            var slot = ImportPatch.FindSlot(module, "sdl2.DLL", "SDL_GL_SwapWindow");

            Assert.NotEqual(0, slot);
            Assert.True(slot > module && slot < module + 0x4000000);
            Assert.Equal(0, ImportPatch.FindSlot(module, "SDL2.dll", "SDL_Nope"));
            Assert.Equal(0, ImportPatch.FindSlot(module, "nope.dll", "SDL_GL_SwapWindow"));
        }
        finally
        {
            FreeLibrary(handle);
        }
    }

    /// <summary>A slot that does not hold the expected value is left alone.</summary>
    [Fact]
    public void Swap_WrongExpected_ChangesNothing()
    {
        var slot = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
        try
        {
            *slot = 0x1111;

            Assert.Equal(0, ImportPatch.Swap((nint)slot, 0x2222, 0x3333));
            Assert.Equal(0x1111, *slot);
        }
        finally
        {
            NativeMemory.Free(slot);
        }
    }

    /// <summary>A slot that holds the expected value gets the replacement, and the old value comes back.</summary>
    [Fact]
    public void Swap_Expected_Replaces()
    {
        var slot = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
        try
        {
            *slot = 0x1111;

            Assert.Equal(0x1111, ImportPatch.Swap((nint)slot, 0x1111, 0x3333));
            Assert.Equal(0x3333, *slot);
        }
        finally
        {
            NativeMemory.Free(slot);
        }
    }
}
