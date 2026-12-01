namespace DDLib.Game;

/// <summary>Reads rule values from the game's `_Rules` object.</summary>
/// <param name="rulesAddress">Address of `_Rules`.</param>
/// <param name="verified">True if the game's code matched what DDLib expects. If false, nothing is read.</param>
public sealed unsafe class Rules(nint rulesAddress, bool verified)
{
    /// <summary>Reads one rule.</summary>
    /// <param name="name">Rule name, like `time_scale_combat`.</param>
    /// <returns>The value, or null if the name is unknown or the reader is off.</returns>
    public float? Read(string name) => verified && Addresses.RuleOffsets.TryGetValue(name, out var offset) ? *(float*)(rulesAddress + offset) : null;

    /// <summary>Makes the reader for the running game. Checks the code that stores the rules first.</summary>
    /// <param name="img">The game image.</param>
    /// <returns>The reader. It is off if the build is unknown or the bytes differ.</returns>
    public static Rules Create(GameImage img)
    {
        var verified = img.IsKnownBuild && new ReadOnlySpan<byte>((void*)(img.Base + Addresses.RuleStoreRva), Addresses.RuleStoreBytes.Length).SequenceEqual(Addresses.RuleStoreBytes);
        if (!verified) Log.Warn($"rules reader off: code at RVA 0x{Addresses.RuleStoreRva:x} is not the expected rule store");
        return new Rules(img.Base + Addresses.RulesRva, verified);
    }
}
