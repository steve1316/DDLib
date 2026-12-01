using System.Diagnostics;
using System.Runtime.InteropServices;
using DDLib.Game;
using DDLib.Mods;

namespace DDLib;

/// <summary>The `ddlib_start` export the winmm proxy calls.</summary>
public static unsafe class Entry
{
    /// <summary>1 once `Start` has run.</summary>
    private static int s_started;

    /// <summary>Win32 `GetModuleHandleW`.</summary>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string name);

    /// <summary>Starts DDLib: log, state hook, then mods. Runs once and never throws.</summary>
    [UnmanagedCallersOnly(EntryPoint = "ddlib_start")]
    public static void Start()
    {
        if (Interlocked.Exchange(ref s_started, 1) != 0) return;
        try
        {
            var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? ".";
            var gameRoot = Path.GetFullPath(Path.Combine(exeDir, "..", ".."));
            Log.Init(Path.Combine(gameRoot, "ddlib.log"));
            Log.Info($"DDLib {typeof(Entry).Assembly.GetName().Version} start, process uptime {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:F0} ms");
            if (GetModuleHandleW("ddx.dll") != 0)
            {
                Log.Warn("ddx.dll is loaded, so DDLib stands down");
                return;
            }

            var bus = new EventBus();
            var img = GameImage.Current();
            if (img.IsKnownBuild) StateHook.Install(img, new CampaignTracker(), bus);
            else Log.Warn($"unknown game build 0x{img.Timestamp:X8}, hooks are off");

            var host = HostApi.Create(bus, () => StateHook.CurrentState);
            var mods = ModDiscovery.Find(gameRoot, ModDiscovery.WorkshopDir(gameRoot));
            var loaded = ModLoader.LoadAll(mods, host, bus);
            Log.Info($"{loaded} of {mods.Count} mods loaded");
        }
        catch (Exception ex)
        {
            Log.Error($"start threw {ex}");
        }
    }
}
