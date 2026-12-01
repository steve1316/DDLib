namespace DDLib.Game;

/// <summary>Raw RVAs and offsets for game build 28385. This is the only file that holds them.</summary>
public static class Addresses
{
    /// <summary>PE header timestamp of the build these addresses are for.</summary>
    public const uint GameTimestamp = 0x6ae4c882;

    /// <summary>RVA of `Darkest::SetNextState`. It takes the app object in `rcx`.</summary>
    public const int SetNextStateRva = 0x7f2b80;

    /// <summary>First 14 bytes of `Darkest::SetNextState`.</summary>
    public static ReadOnlySpan<byte> SetNextStateBytes => [0x40, 0x55, 0x53, 0x56, 0x57, 0x41, 0x56, 0x41, 0x57, 0x48, 0x8D, 0x6C, 0x24, 0xD1];

    /// <summary>Offset of the pending state `int` in the app object.</summary>
    public const int AppPendingStateOffset = 0x2c8;
}
