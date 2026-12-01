namespace DDLib.Game;

/// <summary>The game's top-level app states, in the order of the `as_` name table. The value is what `Darkest::SetNextState` sets.</summary>
public enum AppState
{
    /// <summary>`as_none`.</summary>
    None = 0,

    /// <summary>`as_process_profile`.</summary>
    ProcessProfile = 1,

    /// <summary>`as_load_campaign`.</summary>
    LoadCampaign = 2,

    /// <summary>`as_unload_campaign`.</summary>
    UnloadCampaign = 3,

    /// <summary>`as_restart`.</summary>
    Restart = 4,

    /// <summary>`as_raid_load`.</summary>
    RaidLoad = 5,

    /// <summary>`as_raid_start`.</summary>
    RaidStart = 6,

    /// <summary>`as_raid_start_done_loading`.</summary>
    RaidStartDoneLoading = 7,

    /// <summary>`as_raid_update`.</summary>
    RaidUpdate = 8,

    /// <summary>`as_raid_finish`.</summary>
    RaidFinish = 9,

    /// <summary>`as_raid_results_start`.</summary>
    RaidResultsStart = 10,

    /// <summary>`as_raid_results_update`.</summary>
    RaidResultsUpdate = 11,

    /// <summary>`as_raid_results_finish`.</summary>
    RaidResultsFinish = 12,

    /// <summary>`as_end_game_sequence`.</summary>
    EndGameSequence = 13,

    /// <summary>`as_game_over_start`.</summary>
    GameOverStart = 14,

    /// <summary>`as_game_over_update`.</summary>
    GameOverUpdate = 15,

    /// <summary>`as_game_over_finish`.</summary>
    GameOverFinish = 16,

    /// <summary>`as_raid_result_to_town_transition`.</summary>
    RaidResultToTownTransition = 17,

    /// <summary>`as_town_visit_start`.</summary>
    TownVisitStart = 18,

    /// <summary>`as_town_visit_update`.</summary>
    TownVisitUpdate = 19,

    /// <summary>`as_town_visit_finish`.</summary>
    TownVisitFinish = 20,

    /// <summary>`as_load_boot_assets`.</summary>
    LoadBootAssets = 21,

    /// <summary>`as_fe_flow_start`. The title screen.</summary>
    FeFlowStart = 22,

    /// <summary>`as_fe_flow_update`.</summary>
    FeFlowUpdate = 23,

    /// <summary>`as_fe_flow_finish`.</summary>
    FeFlowFinish = 24,

    /// <summary>`as_loading_screen_wait`.</summary>
    LoadingScreenWait = 25,

    /// <summary>`as_play_pre_raid_video`.</summary>
    PlayPreRaidVideo = 26,

    /// <summary>`as_play_post_raid_video`.</summary>
    PlayPostRaidVideo = 27,
}
