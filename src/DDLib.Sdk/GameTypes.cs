// Types shared by DDLib and mods. Both reference this project, so both sides always agree.
namespace DDLib.Sdk;

/// <summary>Event ids. These numbers are part of the mod ABI, so never change them.</summary>
public enum GameEventId
{
    /// <summary>The app state changed.</summary>
    StateChanged = 1,

    /// <summary>A campaign is open and the player is in it.</summary>
    CampaignOpened = 2,

    /// <summary>The campaign was closed.</summary>
    CampaignClosed = 3,
}

/// <summary>The game's top-level app states, in the order of the game's `as_` name table. These numbers are part of the mod ABI.</summary>
public enum AppState
{
    /// <summary>No state (`as_none`).</summary>
    None = 0,

    /// <summary>Reading the profile (`as_process_profile`).</summary>
    ProcessProfile = 1,

    /// <summary>Loading a campaign (`as_load_campaign`).</summary>
    LoadCampaign = 2,

    /// <summary>Unloading a campaign (`as_unload_campaign`).</summary>
    UnloadCampaign = 3,

    /// <summary>Restarting (`as_restart`).</summary>
    Restart = 4,

    /// <summary>Loading a raid (`as_raid_load`).</summary>
    RaidLoad = 5,

    /// <summary>Raid starting (`as_raid_start`).</summary>
    RaidStart = 6,

    /// <summary>Raid done loading (`as_raid_start_done_loading`).</summary>
    RaidStartDoneLoading = 7,

    /// <summary>In a raid (`as_raid_update`).</summary>
    RaidUpdate = 8,

    /// <summary>Raid ending (`as_raid_finish`).</summary>
    RaidFinish = 9,

    /// <summary>Raid results opening (`as_raid_results_start`).</summary>
    RaidResultsStart = 10,

    /// <summary>On the raid results screen (`as_raid_results_update`).</summary>
    RaidResultsUpdate = 11,

    /// <summary>Raid results closing (`as_raid_results_finish`).</summary>
    RaidResultsFinish = 12,

    /// <summary>End game sequence (`as_end_game_sequence`).</summary>
    EndGameSequence = 13,

    /// <summary>Game over starting (`as_game_over_start`).</summary>
    GameOverStart = 14,

    /// <summary>On the game over screen (`as_game_over_update`).</summary>
    GameOverUpdate = 15,

    /// <summary>Game over closing (`as_game_over_finish`).</summary>
    GameOverFinish = 16,

    /// <summary>Going from raid results to town (`as_raid_result_to_town_transition`).</summary>
    RaidResultToTownTransition = 17,

    /// <summary>Town visit starting (`as_town_visit_start`).</summary>
    TownVisitStart = 18,

    /// <summary>In town (`as_town_visit_update`).</summary>
    TownVisitUpdate = 19,

    /// <summary>Leaving town (`as_town_visit_finish`).</summary>
    TownVisitFinish = 20,

    /// <summary>Loading boot assets (`as_load_boot_assets`).</summary>
    LoadBootAssets = 21,

    /// <summary>Title screen starting (`as_fe_flow_start`).</summary>
    FeFlowStart = 22,

    /// <summary>On the title screen (`as_fe_flow_update`).</summary>
    FeFlowUpdate = 23,

    /// <summary>Leaving the title screen (`as_fe_flow_finish`).</summary>
    FeFlowFinish = 24,

    /// <summary>Waiting on a loading screen (`as_loading_screen_wait`).</summary>
    LoadingScreenWait = 25,

    /// <summary>Playing the pre-raid video (`as_play_pre_raid_video`).</summary>
    PlayPreRaidVideo = 26,

    /// <summary>Playing the post-raid video (`as_play_post_raid_video`).</summary>
    PlayPostRaidVideo = 27,
}

/// <summary>One game event.</summary>
/// <param name="Id">What happened.</param>
/// <param name="From">State before the change.</param>
/// <param name="To">State after the change.</param>
public readonly record struct GameEvent(GameEventId Id, AppState From, AppState To);

/// <summary>How a rule is stored in the game. These numbers are part of the mod ABI.</summary>
public enum RuleType
{
    /// <summary>A 32-bit float.</summary>
    Float = 0,

    /// <summary>A 32-bit signed int.</summary>
    Int = 1,

    /// <summary>One byte, 0 or 1.</summary>
    Bool = 2,
}

/// <summary>Result of a game value call. These numbers are part of the mod ABI.</summary>
public enum ValueStatus
{
    /// <summary>It worked.</summary>
    Ok = 0,

    /// <summary>No such rule, item or mod.</summary>
    Unknown = -1,

    /// <summary>The feature is off: unknown build, changed game code, or a host too old for the call.</summary>
    Off = -2,

    /// <summary>No campaign is loaded, so the game has not filled the value yet.</summary>
    NoCampaign = -3,

    /// <summary>The value is out of range for its type.</summary>
    BadValue = -4,

    /// <summary>Called from a thread other than the game's. Nothing changed.</summary>
    WrongThread = -5,
}
