using System.Runtime.InteropServices;

namespace DDLib.Game;

/// <summary>The loaded `Darkest.exe` image.</summary>
/// <param name="baseAddress">Image base.</param>
/// <param name="timestamp">PE header timestamp.</param>
public sealed class GameImage(nint baseAddress, uint timestamp)
{
    /// <summary>Image base.</summary>
    public nint Base { get; } = baseAddress;

    /// <summary>PE header timestamp. It identifies the build.</summary>
    public uint Timestamp { get; } = timestamp;

    /// <summary>True if this is the build `Addresses` was made for.</summary>
    public bool IsKnownBuild => Timestamp == Addresses.GameTimestamp;

    /// <summary>True if the image holds the expected bytes at an RVA.</summary>
    /// <param name="rva">Where to look.</param>
    /// <param name="expected">The bytes.</param>
    /// <returns>The answer.</returns>
    public unsafe bool Matches(int rva, ReadOnlySpan<byte> expected) => new ReadOnlySpan<byte>((void*)(Base + rva), expected.Length).SequenceEqual(expected);

    /// <summary>Reads the running game's image.</summary>
    /// <returns>The image.</returns>
    public static unsafe GameImage Current()
    {
        var b = NativeLibrary.GetMainProgramHandle();
        var peHeader = b + *(int*)(b + 0x3c);
        return new GameImage(b, *(uint*)(peHeader + 8));
    }
}
