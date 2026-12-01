namespace DDLib.Game;

/// <summary>Reads and writes rules in the game's `_Rules` object. Every write goes through `GameValues`, so it is undone when the campaign closes.</summary>
/// <param name="rulesAddress">Address of `_Rules`.</param>
/// <param name="table">Every rule DDLib knows.</param>
/// <param name="verified">Keys whose store code matched. The rest are off.</param>
/// <param name="values">Store that does the writes.</param>
/// <param name="inCampaign">True while a campaign is loaded, so `_Rules` holds real values.</param>
public sealed unsafe class Rules(nint rulesAddress, IReadOnlyList<RuleEntry> table, IReadOnlySet<string> verified, GameValues values, Func<bool> inCampaign)
{
    /// <summary>Every known rule by key.</summary>
    private readonly Dictionary<string, RuleEntry> _byKey = table.ToDictionary(e => e.Key);

    /// <summary>The rules that are on, sorted by key.</summary>
    public IReadOnlyList<RuleEntry> Keys { get; } = [.. table.Where(e => verified.Contains(e.Key)).OrderBy(e => e.Key, StringComparer.Ordinal)];

    /// <summary>Finds a rule and checks it can be used now.</summary>
    /// <param name="key">Rule key.</param>
    /// <param name="entry">The rule, when the result is `Ok`.</param>
    /// <returns>`Unknown`, `Off`, `NoCampaign` or `Ok`, checked in that order.</returns>
    private ValueStatus Find(string key, out RuleEntry entry)
    {
        if (!_byKey.TryGetValue(key, out entry!)) return ValueStatus.Unknown;
        if (!verified.Contains(key)) return ValueStatus.Off;
        return inCampaign() ? ValueStatus.Ok : ValueStatus.NoCampaign;
    }

    /// <summary>Reads a rule.</summary>
    /// <param name="key">Rule key, like `time_scale_combat`.</param>
    /// <param name="value">The value. Ints and bools come back as whole numbers.</param>
    /// <returns>`Ok`, or why it could not read.</returns>
    public ValueStatus TryGet(string key, out double value)
    {
        value = 0;
        var status = Find(key, out var e);
        if (status != ValueStatus.Ok) return status;
        var p = rulesAddress + e.Offset;
        value = e.Type switch
        {
            RuleType.Float => *(float*)p,
            RuleType.Int => *(int*)p,
            _ => *(byte*)p,
        };
        return ValueStatus.Ok;
    }

    /// <summary>Writes a rule. Ints round half away from zero, and bools take 0 or 1.</summary>
    /// <param name="mod">Mod handle of the writer.</param>
    /// <param name="key">Rule key.</param>
    /// <param name="value">New value.</param>
    /// <returns>`Ok`, or why nothing was written.</returns>
    public ValueStatus Set(nint mod, string key, double value)
    {
        var status = Find(key, out var e);
        if (status != ValueStatus.Ok) return status;
        if (!double.IsFinite(value)) return ValueStatus.BadValue;
        byte[] bytes;
        switch (e.Type)
        {
            case RuleType.Float:
                var f = (float)value;
                if (!float.IsFinite(f)) return ValueStatus.BadValue;
                bytes = BitConverter.GetBytes(f);
                break;
            case RuleType.Int:
                var r = Math.Round(value, MidpointRounding.AwayFromZero);
                if (r is < int.MinValue or > int.MaxValue) return ValueStatus.BadValue;
                bytes = BitConverter.GetBytes((int)r);
                break;
            default:
                if (value is not (0 or 1)) return ValueStatus.BadValue;
                bytes = [(byte)value];
                break;
        }
        values.Write(mod, key, rulesAddress + e.Offset, bytes);
        return ValueStatus.Ok;
    }

    /// <summary>Puts the game's value back. `Ok` even when the rule was never changed.</summary>
    /// <param name="key">Rule key.</param>
    /// <returns>`Ok`, or why it could not reset.</returns>
    public ValueStatus Reset(string key)
    {
        var status = Find(key, out var e);
        if (status != ValueStatus.Ok) return status;
        values.Reset(rulesAddress + e.Offset);
        return ValueStatus.Ok;
    }

    /// <summary>Makes the rules for the running game.</summary>
    /// <param name="img">The game image.</param>
    /// <param name="values">Store that does the writes.</param>
    /// <param name="inCampaign">True while a campaign is loaded.</param>
    /// <returns>The rules. Keys whose code differs are off.</returns>
    public static Rules Create(GameImage img, GameValues values, Func<bool> inCampaign) =>
        Create(img, img.Base + Addresses.RulesRva, Addresses.RuleTable, values, inCampaign);

    /// <summary>Makes rules over any image and table. Checks each key's store bytes and logs every mismatch.</summary>
    /// <param name="img">The image holding the store code.</param>
    /// <param name="rulesAddress">Address of `_Rules`.</param>
    /// <param name="table">Rules to check.</param>
    /// <param name="values">Store that does the writes.</param>
    /// <param name="inCampaign">True while a campaign is loaded.</param>
    /// <returns>The rules.</returns>
    public static Rules Create(GameImage img, nint rulesAddress, IReadOnlyList<RuleEntry> table, GameValues values, Func<bool> inCampaign)
    {
        var on = new HashSet<string>();
        if (img.IsKnownBuild)
        {
            foreach (var e in table)
            {
                if (img.Matches(e.StoreRva, e.StoreBytes)) on.Add(e.Key);
                else Log.Warn($"rule {e.Key} off: code at RVA 0x{e.StoreRva:x} is not the expected store");
            }
        }
        Log.Info($"rules: {on.Count} of {table.Count} keys on");
        return new Rules(rulesAddress, table, on, values, inCampaign);
    }
}
