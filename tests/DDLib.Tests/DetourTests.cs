using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DDLib.Hooks;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for `Detour` and `TrampolineArena`, run on real x64 code in test pages.</summary>
public sealed unsafe class DetourTests
{
    /// <summary>`mov eax, 1` three times, then `ret`. Returns 1.</summary>
    private static readonly byte[] ReturnOne = [0xB8, 0x01, 0, 0, 0, 0xB8, 0x01, 0, 0, 0, 0xB8, 0x01, 0, 0, 0, 0xC3];

    /// <summary>Original function saved by the current test.</summary>
    private static delegate* unmanaged<int> s_orig;

    /// <summary>Win32 `VirtualAlloc`.</summary>
    [DllImport("kernel32.dll")]
    private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);

    /// <summary>Makes a new executable page holding `code` at its start.</summary>
    /// <param name="code">The bytes.</param>
    /// <returns>Page address.</returns>
    private static nint NewCodePage(byte[] code)
    {
        var page = VirtualAlloc(0, 4096, 0x3000, 0x40);
        Assert.NotEqual(0, page);
        Marshal.Copy(code, 0, page, code.Length);
        return page;
    }

    /// <summary>Copies the first bytes of `p`.</summary>
    /// <param name="p">Address.</param>
    /// <param name="n">Byte count.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Bytes(nint p, int n)
    {
        var b = new byte[n];
        Marshal.Copy(p, b, 0, n);
        return b;
    }

    /// <summary>Detour that adds 10 to the original's result.</summary>
    /// <returns>Original plus 10.</returns>
    [UnmanagedCallersOnly]
    private static int AddTen() => s_orig() + 10;

    /// <summary>The hook runs and the trampoline still calls the original.</summary>
    [Fact]
    public void Install_HooksAndTrampolineCallsOriginal()
    {
        var target = NewCodePage(ReturnOne);

        var orig = Detour.Install(target, ReturnOne.AsSpan(0, 15), (nint)(delegate* unmanaged<int>)&AddTen, out var error);

        Assert.Null(error);
        s_orig = (delegate* unmanaged<int>)orig;
        Assert.Equal(11, ((delegate* unmanaged<int>)target)());
    }

    /// <summary>A RIP-relative load in the moved bytes still reads the right address.</summary>
    [Fact]
    public void Install_MovesRipRelativeLoad()
    {
        // mov eax, [rip + 0xFA] reads the int at page + 0x100. Then 8 nops and ret.
        byte[] code = [0x8B, 0x05, 0xFA, 0x00, 0x00, 0x00, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0xC3];
        var target = NewCodePage(code);
        *(int*)(target + 0x100) = 42;

        var orig = Detour.Install(target, code.AsSpan(0, 6), (nint)(delegate* unmanaged<int>)&AddTen, out var error);

        Assert.Null(error);
        s_orig = (delegate* unmanaged<int>)orig;
        Assert.Equal(52, ((delegate* unmanaged<int>)target)());
    }

    /// <summary>Wrong bytes mean no hook and no change.</summary>
    [Fact]
    public void Install_RefusesWrongBytes()
    {
        var target = NewCodePage(ReturnOne);
        var expected = ReturnOne[..15];
        expected[3] = 0x7F;

        var orig = Detour.Install(target, expected, (nint)(delegate* unmanaged<int>)&AddTen, out var error);

        Assert.Equal(0, orig);
        Assert.Contains("bytes", error);
        Assert.Equal(ReturnOne, Bytes(target, ReturnOne.Length));
    }

    /// <summary>A `ret` inside the first 14 bytes means no hook and no change.</summary>
    [Fact]
    public void Install_RefusesBranchInStolenBytes()
    {
        byte[] code = [0xB8, 0x01, 0, 0, 0, 0xC3, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC];
        var target = NewCodePage(code);

        var orig = Detour.Install(target, code.AsSpan(0, 6), (nint)(delegate* unmanaged<int>)&AddTen, out var error);

        Assert.Equal(0, orig);
        Assert.NotNull(error);
        Assert.Equal(code, Bytes(target, code.Length));
    }

    /// <summary>Arena memory is within 1 GB of the address asked for.</summary>
    [Fact]
    public void Arena_AllocIsNear()
    {
        var near = NewCodePage(ReturnOne);

        var p = TrampolineArena.Alloc(near, 64);

        Assert.NotEqual(0, p);
        Assert.True(Math.Abs((long)p - (long)near) < 1L << 30, $"0x{p:X} is far from 0x{near:X}");
    }
}
