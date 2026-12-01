using System.Runtime.InteropServices;
using DDLib.Sdk;

namespace DDLib.TestMod;

/// <summary>Test mod. On each campaign open it changes a few game values, unless `ddlib.testmod.off` is in the game folder.</summary>
public static class Mod
{
    /// <summary>Called by DDLib once at start.</summary>
    /// <param name="host">The host table.</param>
    /// <param name="mod">Our mod handle.</param>
    /// <returns>0 on success.</returns>
    [UnmanagedCallersOnly(EntryPoint = "ddlib_mod_init")]
    public static int Init(nint host, nint mod) => DDLibMod.Start(host, mod, () =>
    {
        DDLibMod.On(GameEventId.CampaignOpened, _ => Opened());
        DDLibMod.On(GameEventId.CampaignClosed, _ => DDLibMod.Log("campaign closed"));
        DDLibMod.Log($"test mod ready, {DDLibMod.Rules.Keys.Count} rule keys");
        return true;
    });

    /// <summary>True if the off flag file is in the game folder. The exe sits two folders below it.</summary>
    /// <returns>The answer.</returns>
    private static bool IsOff()
    {
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? ".";
        return File.Exists(Path.Combine(exeDir, "..", "..", "ddlib.testmod.off"));
    }

    /// <summary>Sets combat speed 2, positive locked quirks 5, provision stack 24 and roster bonus 2, and logs each result.</summary>
    private static void Opened()
    {
        if (IsOff())
        {
            DDLibMod.Log("campaign opened, ddlib.testmod.off is set so nothing is changed");
            return;
        }
        DDLibMod.Log($"campaign opened: time_scale_combat {DDLibMod.Rules.Set("time_scale_combat", 2)}");
        DDLibMod.Log($"quirks_max_locked_positive {DDLibMod.Rules.Set("quirks_max_locked_positive", 5)}");
        DDLibMod.Log($"provision stack {DDLibMod.Items.SetStackLimit("provision", "", 24)}");
        DDLibMod.Log($"roster bonus {DDLibMod.Roster.SetBonus(2)}");
    }
}
