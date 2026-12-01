namespace DDLib.Game;

/// <summary>Raw RVAs and offsets for game build 28385. This is the only file that holds them.</summary>
public static class Addresses
{
    /// <summary>PE header timestamp of the build these addresses are for.</summary>
    public const uint GameTimestamp = 0x6ae4c882;

    /// <summary>RVA of the per-frame app state update. It takes no arguments and runs the enter code when the state is new.</summary>
    public const int StateUpdateRva = 0x3dce10;

    /// <summary>First 0x43 bytes of the state update. They end with the load of the current state global, so they also pin `CurrentStateRva`.</summary>
    public static ReadOnlySpan<byte> StateUpdateBytes =>
    [
        0x40, 0x55, 0x53, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48, 0x8D, 0xAC, 0x24, 0x18, 0xFD, 0xFF, 0xFF, 0x48, 0x81, 0xEC,
        0xE8, 0x03, 0x00, 0x00, 0x48, 0x8B, 0x05, 0x8D, 0xA0, 0xCB, 0x00, 0x48, 0x33, 0xC4, 0x48, 0x89, 0x85, 0xD8, 0x02, 0x00, 0x00, 0x45, 0x33, 0xE4,
        0x44, 0x89, 0x64, 0x24, 0x60, 0x8B, 0x0D, 0x1D, 0x18, 0x69, 0x02, 0x8B, 0x05, 0x13, 0x18, 0x69, 0x02, 0x3B, 0xC8,
    ];

    /// <summary>RVA of the current app state `int`. The state update loads it at +0x3b.</summary>
    public const int CurrentStateRva = 0x2a6e664;

    /// <summary>RVA of the `_Rules` object. It is the object itself, not a pointer to it. The game fills it when a campaign loads.</summary>
    public const int RulesRva = 0x2add250;

    /// <summary>RVA of the code that stores `time_scale_combat` into `_Rules`.</summary>
    public const int RuleStoreRva = 0x4f8b2a;

    /// <summary>`cvtsd2ss xmm1, xmm0` then `movss [rip+0x25e4e76], xmm1`. The store target is `RulesRva` + 0x75c, so these bytes pin both.</summary>
    public static ReadOnlySpan<byte> RuleStoreBytes => [0xF2, 0x0F, 0x5A, 0xC8, 0xF3, 0x0F, 0x11, 0x0D, 0x76, 0x4E, 0x5E, 0x02];

    /// <summary>Offsets of the rules DDLib can read, inside `_Rules`. Each is a `float`.</summary>
    public static IReadOnlyDictionary<string, int> RuleOffsets { get; } = new Dictionary<string, int> { ["time_scale_combat"] = 0x75c };
}
