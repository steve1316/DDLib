using System.Runtime.InteropServices;
using DDLib.Sdk;

namespace DDLib.TestMod;

/// <summary>Test mod. It logs each campaign open and close.</summary>
public static class Mod
{
    /// <summary>Called by DDLib once at start.</summary>
    /// <param name="host">The host table.</param>
    /// <param name="mod">Our mod handle.</param>
    /// <returns>0 on success.</returns>
    [UnmanagedCallersOnly(EntryPoint = "ddlib_mod_init")]
    public static int Init(nint host, nint mod)
    {
        try
        {
            if (!DDLibMod.Init(host, mod)) return 1;
            DDLibMod.On(GameEventId.CampaignOpened, _ => DDLibMod.Log("campaign opened"));
            DDLibMod.On(GameEventId.CampaignClosed, _ => DDLibMod.Log("campaign closed"));
            DDLibMod.Log("test mod ready");
            return 0;
        }
        catch
        {
            return 1;
        }
    }
}
