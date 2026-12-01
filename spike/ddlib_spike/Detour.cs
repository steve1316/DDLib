using System.Runtime.InteropServices;
using Iced.Intel;

namespace DDLibSpike;

/// <summary>Simple x64 function hook.</summary>
internal static unsafe class Detour
{
    /// <summary>Size of the jump we write.</summary>
    private const int JmpAbsSize = 14;

    /// <summary>Collects Iced output bytes.</summary>
    private sealed class ListWriter : CodeWriter
    {
        /// <summary>Bytes written.</summary>
        public readonly List<byte> Bytes = new();

        /// <summary>Adds a byte.</summary>
        /// <param name="value">The byte.</param>
        public override void WriteByte(byte value) => Bytes.Add(value);
    }

    /// <summary>Win32 `VirtualAlloc`.</summary>
    [DllImport("kernel32.dll")]
    private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);

    /// <summary>Win32 `VirtualProtect`.</summary>
    [DllImport("kernel32.dll")]
    private static extern bool VirtualProtect(nint address, nuint size, uint protect, out uint old);

    /// <summary>Win32 `FlushInstructionCache`.</summary>
    [DllImport("kernel32.dll")]
    private static extern bool FlushInstructionCache(nint process, nint address, nuint size);

    /// <summary>Writes a jump.</summary>
    /// <param name="at">Where.</param>
    /// <param name="dest">Jump target.</param>
    private static void WriteJmpAbs(byte* at, ulong dest)
    {
        at[0] = 0xFF;
        at[1] = 0x25;
        *(int*)(at + 2) = 0;
        *(ulong*)(at + 6) = dest;
    }

    /// <summary>Hooks a function.</summary>
    /// <param name="target">Function to hook.</param>
    /// <param name="expected">Bytes the function must start with.</param>
    /// <param name="detour">Our function.</param>
    /// <param name="error">Why it failed.</param>
    /// <returns>A pointer that calls the original, or 0.</returns>
    public static nint Install(nint target, byte[] expected, nint detour, out string? error)
    {
        var p = (byte*)target;
        for (var i = 0; i < expected.Length; i++)
        {
            if (p[i] != expected[i])
            {
                error = $"unexpected byte at +{i}: {p[i]:X2} != {expected[i]:X2}";
                return 0;
            }
        }

        var code = new byte[64];
        Marshal.Copy(target, code, 0, code.Length);
        var decoder = Iced.Intel.Decoder.Create(64, new ByteArrayCodeReader(code), (ulong)target);
        var stolen = new List<Instruction>();
        var length = 0;
        while (length < JmpAbsSize)
        {
            decoder.Decode(out var ins);
            if (ins.IsInvalid || ins.FlowControl is FlowControl.Return or FlowControl.UnconditionalBranch or FlowControl.IndirectBranch)
            {
                error = $"cannot steal instruction at +{length}: {ins}";
                return 0;
            }
            stolen.Add(ins);
            length += ins.Length;
        }

        var tramp = VirtualAlloc(0, 4096, 0x3000, 0x40);
        if (tramp == 0)
        {
            error = "VirtualAlloc failed";
            return 0;
        }

        var writer = new ListWriter();
        if (!BlockEncoder.TryEncode(64, new InstructionBlock(writer, stolen, (ulong)tramp), out var encError, out _))
        {
            error = "relocation failed: " + encError;
            return 0;
        }

        var t = (byte*)tramp;
        for (var i = 0; i < writer.Bytes.Count; i++)
        {
            t[i] = writer.Bytes[i];
        }
        WriteJmpAbs(t + writer.Bytes.Count, (ulong)target + (ulong)length);

        if (!VirtualProtect(target, (nuint)length, 0x40, out var old))
        {
            error = "VirtualProtect failed";
            return 0;
        }
        WriteJmpAbs(p, (ulong)detour);
        for (var i = JmpAbsSize; i < length; i++)
        {
            p[i] = 0xCC;
        }
        VirtualProtect(target, (nuint)length, old, out _);
        FlushInstructionCache(-1, target, (nuint)length);

        error = null;
        return tramp;
    }
}
