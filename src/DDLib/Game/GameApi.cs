namespace DDLib.Game;

/// <summary>Everything mods can change in the game, plus the restore that undoes it when the campaign closes.</summary>
/// <param name="rules">Rules.</param>
/// <param name="items">Item stack limits.</param>
/// <param name="roster">Roster slots.</param>
/// <param name="values">Store that does every write.</param>
/// <param name="gameThread">Managed id of the thread DDLib started on. The first game update replaces it with the game's update thread.</param>
/// <param name="inCampaign">True while a campaign is loaded.</param>
public sealed class GameApi(Rules rules, Items items, RosterSlots roster, GameValues values, int gameThread, Func<bool> inCampaign)
{
    /// <summary>Managed id of the only thread that may change values.</summary>
    private int _gameThread = gameThread;

    /// <summary>The running game's API, or null before DDLib starts or when it stood down.</summary>
    public static GameApi? Current { get; set; }

    /// <summary>Rules.</summary>
    public Rules Rules => rules;

    /// <summary>Item stack limits.</summary>
    public Items Items => items;

    /// <summary>Roster slots.</summary>
    public RosterSlots Roster => roster;

    /// <summary>Store that does every write.</summary>
    public GameValues Values => values;

    /// <summary>True while a campaign is loaded.</summary>
    public bool InCampaign => inCampaign();

    /// <summary>True when called on the game thread.</summary>
    public bool OnGameThread => Environment.CurrentManagedThreadId == Volatile.Read(ref _gameThread);

    /// <summary>Runs before each game update, on the game's update thread, which it binds as the game thread.</summary>
    /// <remarks>When the update closes the campaign, it restores every value and drops every roster slot while the campaign's memory is still live.</remarks>
    /// <param name="closing">True if this update closes the campaign.</param>
    public void BeforeUpdate(bool closing)
    {
        Volatile.Write(ref _gameThread, Environment.CurrentManagedThreadId);
        if (!closing) return;
        try
        {
            values.RestoreAll();
        }
        finally
        {
            roster.Clear();
        }
    }

    /// <summary>Sets a mod's roster bonus.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="bonus">Slots to add.</param>
    /// <returns>`Off` without the roster hook, `NoCampaign` before a campaign loads, else `Ok`.</returns>
    public ValueStatus SetRosterBonus(nint mod, int bonus) => SetRoster(() => roster.SetBonus(mod, bonus));

    /// <summary>Sets a mod's roster cap.</summary>
    /// <param name="mod">Mod handle.</param>
    /// <param name="cap">The cap.</param>
    /// <returns>`Off` without the roster hook, `NoCampaign` before a campaign loads, else `Ok`.</returns>
    public ValueStatus SetRosterCap(nint mod, int cap) => SetRoster(() => roster.SetCap(mod, cap));

    /// <summary>Runs a roster write if the hook is in and a campaign is loaded. Closing the campaign clears every slot.</summary>
    /// <param name="write">The write.</param>
    /// <returns>The status.</returns>
    private ValueStatus SetRoster(Action write)
    {
        if (!roster.Hooked) return ValueStatus.Off;
        if (!inCampaign()) return ValueStatus.NoCampaign;
        write();
        return ValueStatus.Ok;
    }
}
