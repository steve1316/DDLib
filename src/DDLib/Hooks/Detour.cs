using System.Runtime.InteropServices;
using Iced.Intel;

namespace DDLib.Hooks;

/// <summary>x64 function hooks.</summary>
public static unsafe class Detour
{
    /// <summary>Size of the absolute jump we write: `jmp [rip+0]` then the 8-byte address.</summary>
    private const int JmpAbsSize = 14;

    /// <summary>Trampoline size: room for the moved instructions plus the jump back.</summary>
    private const int TrampolineSize = 96;

    /// <summary>Collects Iced output bytes.</summary>
    private sealed class ListWriter : CodeWriter
    {
        /// <summary>Bytes written.</summary>
        public readonly List<byte> Bytes = [];

        /// <summary>Adds a byte.</summary>
        /// <param name="value">The byte.</param>
        public override void WriteByte(byte value) => Bytes.Add(value);
    }

    /// <summary>Win32 `VirtualProtect`.</summary>
    [DllImport("kernel32.dll")]
    private static extern bool VirtualProtect(nint address, nuint size, uint protect, out uint old);

    /// <summary>Win32 `FlushInstructionCache`.</summary>
    [DllImport("kernel32.dll")]
    private static extern bool FlushInstructionCache(nint process, nint address, nuint size);

    /// <summary>Writes an absolute jump.</summary>
    /// <param name="at">Where to write it.</param>
    /// <param name="dest">Jump target.</param>
    private static void WriteJmpAbs(byte* at, ulong dest)
    {
        at[0] = 0xFF;
        at[1] = 0x25;
        *(int*)(at + 2) = 0;
        *(ulong*)(at + 6) = dest;
    }

    /// <summary>Decodes the instructions the jump will overwrite.</summary>
    /// <param name="target">Function start.</param>
    /// <param name="length">Total length of the instructions.</param>
    /// <param name="error">Why they cannot be moved.</param>
    /// <returns>The instructions, or null.</returns>
    private static List<Instruction>? Steal(nint target, out int length, out string? error)
    {
        var code = new byte[64];
        Marshal.Copy(target, code, 0, code.Length);
        var decoder = Iced.Intel.Decoder.Create(64, new ByteArrayCodeReader(code), (ulong)target);
        var stolen = new List<Instruction>();
        length = 0;
        while (length < JmpAbsSize)
        {
            decoder.Decode(out var ins);
            if (ins.IsInvalid || ins.FlowControl is not (FlowControl.Next or FlowControl.Call))
            {
                error = $"cannot move instruction at +{length}: {ins}";
                return null;
            }
            stolen.Add(ins);
            length += ins.Length;
        }
        error = null;
        return stolen;
    }

    /// <summary>Reads a hook's trampoline, spinning until it is set. The jump is written just before the trampoline is stored, so a detour may run first.</summary>
    /// <param name="orig">The field `Install`'s result is stored in.</param>
    /// <returns>The trampoline.</returns>
    public static nint WaitForOriginal(ref nint orig)
    {
        var p = Volatile.Read(ref orig);
        while (p == 0)
        {
            Thread.SpinWait(20);
            p = Volatile.Read(ref orig);
        }
        return p;
    }

    /// <summary>Hooks a function. Nothing changes unless every check passes.</summary>
    /// <param name="target">Function to hook.</param>
    /// <param name="expected">Bytes the function must start with.</param>
    /// <param name="detour">Our function.</param>
    /// <param name="error">Why it failed, or null.</param>
    /// <returns>A pointer that calls the original, or 0.</returns>
    public static nint Install(nint target, ReadOnlySpan<byte> expected, nint detour, out string? error)
    {
        var p = (byte*)target;
        for (var i = 0; i < expected.Length; i++)
        {
            if (p[i] != expected[i])
            {
                error = $"bytes do not match at +{i}: {p[i]:X2} != {expected[i]:X2}";
                return 0;
            }
        }

        var stolen = Steal(target, out var length, out error);
        if (stolen == null) return 0;

        var tramp = TrampolineArena.Alloc(target, TrampolineSize);
        if (tramp == 0)
        {
            error = "no free memory near the target";
            return 0;
        }

        var writer = new ListWriter();
        if (!BlockEncoder.TryEncode(64, new InstructionBlock(writer, stolen, (ulong)tramp), out var encError, out _))
        {
            error = "could not move instructions: " + encError;
            return 0;
        }
        if (writer.Bytes.Count + JmpAbsSize > TrampolineSize)
        {
            error = "moved instructions are too long";
            return 0;
        }

        var t = (byte*)tramp;
        for (var i = 0; i < writer.Bytes.Count; i++) t[i] = writer.Bytes[i];
        WriteJmpAbs(t + writer.Bytes.Count, (ulong)target + (ulong)length);

        if (!VirtualProtect(target, (nuint)length, 0x40, out var old))
        {
            error = "VirtualProtect failed";
            return 0;
        }
        WriteJmpAbs(p, (ulong)detour);
        for (var i = JmpAbsSize; i < length; i++) p[i] = 0xCC;
        VirtualProtect(target, (nuint)length, old, out _);
        FlushInstructionCache(-1, target, (nuint)length);
        return tramp;
    }
}
