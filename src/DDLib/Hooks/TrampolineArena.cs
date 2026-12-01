using System.Runtime.InteropServices;

namespace DDLib.Hooks;

/// <summary>Hands out executable memory close to a given address.</summary>
/// <remarks>Trampolines must sit within 2 GB of the code they copy, so RIP-relative instructions still reach. We keep them within 1 GB.</remarks>
public static class TrampolineArena
{
    /// <summary>Size of each block we reserve. This is the Windows allocation granularity.</summary>
    private const int BlockSize = 64 * 1024;

    /// <summary>How far from the asked-for address a slice may be.</summary>
    private const long MaxDistance = 1L << 30;

    /// <summary>A reserved block and how much of it is used.</summary>
    private sealed class Block
    {
        /// <summary>Block start.</summary>
        public nint Start;

        /// <summary>Bytes used so far.</summary>
        public int Used;
    }

    /// <summary>Blocks reserved so far.</summary>
    private static readonly List<Block> Blocks = [];

    /// <summary>Guards `Blocks`.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Win32 `VirtualAlloc`.</summary>
    [DllImport("kernel32.dll")]
    private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);

    /// <summary>Gets executable memory within 1 GB of `near`.</summary>
    /// <param name="near">Address the memory must be close to.</param>
    /// <param name="size">Bytes needed. At most 64 KB.</param>
    /// <returns>16-byte aligned memory, or 0 if none could be found.</returns>
    public static nint Alloc(nint near, int size)
    {
        if (size <= 0 || size > BlockSize) return 0;
        size = (size + 15) & ~15;
        lock (Gate)
        {
            var block = Blocks.Find(b => IsNear(b.Start, near) && b.Used + size <= BlockSize) ?? Reserve(near);
            if (block == null) return 0;
            var p = block.Start + block.Used;
            block.Used += size;
            return p;
        }
    }

    /// <summary>Tells if a block start is close enough to `near` for every slice in it.</summary>
    /// <param name="start">Block start.</param>
    /// <param name="near">Target address.</param>
    /// <returns>True if close enough.</returns>
    private static bool IsNear(nint start, nint near) => Math.Abs((long)start - (long)near) + BlockSize < MaxDistance;

    /// <summary>Reserves a new block near `near`, trying below it first, then above.</summary>
    /// <param name="near">Target address.</param>
    /// <returns>The block, or null.</returns>
    private static Block? Reserve(nint near)
    {
        var center = (long)near & ~(long)(BlockSize - 1);
        for (long step = BlockSize; step + BlockSize < MaxDistance; step += BlockSize)
        {
            foreach (var at in (ReadOnlySpan<long>)[center - step, center + step])
            {
                if (at <= 0) continue;
                var p = VirtualAlloc((nint)at, BlockSize, 0x3000, 0x40);
                if (p == 0) continue;
                var block = new Block { Start = p };
                Blocks.Add(block);
                return block;
            }
        }
        return null;
    }
}
