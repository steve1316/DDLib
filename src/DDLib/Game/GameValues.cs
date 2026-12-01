using DDLib.Mods;

namespace DDLib.Game;

/// <summary>Does every write DDLib makes to game memory. It saves the game's own value the first time, so reset and restore can put it back.</summary>
public sealed unsafe class GameValues
{
    /// <summary>One changed value.</summary>
    /// <param name="Saved">The game's bytes from before the first write.</param>
    /// <param name="Owner">Mod that wrote it last.</param>
    /// <param name="What">Name for the log, like a rule key.</param>
    /// <param name="Live">Says whether the address is still the game's live value. Null means always.</param>
    private sealed record Change(byte[] Saved, nint Owner, string What, Func<bool>? Live);

    /// <summary>Changed values by address.</summary>
    private readonly Dictionary<nint, Change> _changes = [];

    /// <summary>How many values are changed now.</summary>
    public int Count => _changes.Count;

    /// <summary>Writes a value. Saves the game's bytes first if this address is new. Logs a warning when a different mod changed it before.</summary>
    /// <param name="mod">Mod handle of the writer.</param>
    /// <param name="what">Name for the log.</param>
    /// <param name="address">Where to write.</param>
    /// <param name="value">The bytes to write. Its length is the value's size.</param>
    /// <param name="live">Checked before `RestoreAll` writes back. If it says false, the memory may be freed, so it is skipped.</param>
    public void Write(nint mod, string what, nint address, ReadOnlySpan<byte> value, Func<bool>? live = null)
    {
        var target = new Span<byte>((void*)address, value.Length);
        if (_changes.TryGetValue(address, out var old))
        {
            if (old.Owner != mod) Log.Warn($"{ModRegistry.Name(mod)} overwrote {ModRegistry.Name(old.Owner)}'s change to {what}");
            _changes[address] = old with { Owner = mod };
        }
        else
        {
            _changes[address] = new Change(target.ToArray(), mod, what, live);
        }
        value.CopyTo(target);
    }

    /// <summary>Puts the game's value back at one address and forgets it.</summary>
    /// <param name="address">The address.</param>
    /// <returns>False if nothing was changed there.</returns>
    public bool Reset(nint address)
    {
        if (!_changes.Remove(address, out var c)) return false;
        c.Saved.CopyTo(new Span<byte>((void*)address, c.Saved.Length));
        return true;
    }

    /// <summary>Puts every changed value back and empties the store. Values whose memory is no longer live are dropped without a write.</summary>
    /// <returns>How many values were restored.</returns>
    public int RestoreAll()
    {
        var n = 0;
        var dead = 0;
        foreach (var (address, c) in _changes.ToList())
        {
            if (c.Live?.Invoke() == false)
            {
                _changes.Remove(address);
                dead++;
            }
            else
            {
                n += Reset(address) ? 1 : 0;
            }
        }
        if (n + dead > 0) Log.Info($"restored {n} values, skipped {dead} no longer loaded");
        return n;
    }
}
