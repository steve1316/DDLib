using System.Runtime.InteropServices;
using System.Text;

namespace DDLib.Hooks;

/// <summary>Finds and swaps entries in a module's import table, to hook a call the module makes into another DLL.</summary>
public static unsafe class ImportPatch
{
    /// <summary>`PAGE_READWRITE`.</summary>
    private const uint PageReadWrite = 0x04;

    /// <summary>Win32 `VirtualProtect`.</summary>
    /// <param name="address">Start of the range.</param>
    /// <param name="size">Size of the range.</param>
    /// <param name="protect">New protection.</param>
    /// <param name="old">Old protection.</param>
    /// <returns>True on success.</returns>
    [DllImport("kernel32.dll")]
    private static extern bool VirtualProtect(nint address, nuint size, uint protect, out uint old);

    /// <summary>Finds the import table slot a module calls a function through.</summary>
    /// <param name="module">Base of the mapped module.</param>
    /// <param name="dll">Imported DLL name. Case does not matter.</param>
    /// <param name="function">Imported function name.</param>
    /// <returns>The slot address, or 0 if the module does not import it by name.</returns>
    public static nint FindSlot(nint module, string dll, string function)
    {
        var pe = module + *(int*)(module + 0x3c);
        var optional = pe + 24;
        var imports = *(int*)(optional + 112 + 8);
        if (imports == 0) return 0;

        var wanted = Encoding.ASCII.GetBytes(function);
        for (var desc = module + imports; *(int*)(desc + 12) != 0; desc += 20)
        {
            var name = Marshal.PtrToStringAnsi(module + *(int*)(desc + 12));
            if (!string.Equals(name, dll, StringComparison.OrdinalIgnoreCase)) continue;

            var names = *(int*)desc;
            var slots = *(int*)(desc + 16);
            var lookup = (long*)(module + (names != 0 ? names : slots));
            for (var i = 0; lookup[i] != 0; i++)
            {
                // A set top bit means import by ordinal, which has no name.
                if (lookup[i] < 0) continue;
                var importName = MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)(module + (int)lookup[i] + 2));
                if (importName.SequenceEqual(wanted)) return module + slots + i * sizeof(nint);
            }
        }
        return 0;
    }

    /// <summary>Puts `replacement` in an import slot, but only if it still holds `expected`.</summary>
    /// <param name="slot">The slot address.</param>
    /// <param name="expected">The value the slot must hold, normally the real function address.</param>
    /// <param name="replacement">The new value.</param>
    /// <returns>The old value, or 0 if the slot did not hold `expected` and nothing changed.</returns>
    public static nint Swap(nint slot, nint expected, nint replacement)
    {
        if (!VirtualProtect(slot, (nuint)sizeof(nint), PageReadWrite, out var old)) return 0;
        var was = Interlocked.CompareExchange(ref *(nint*)slot, replacement, expected);
        VirtualProtect(slot, (nuint)sizeof(nint), old, out _);
        return was == expected ? was : 0;
    }
}
