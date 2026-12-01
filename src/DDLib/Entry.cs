using System.Diagnostics;
using System.Runtime.InteropServices;
using DDLib.Dev;
using DDLib.Game;
using DDLib.Mods;

namespace DDLib;

/// <summary>The `ddlib_start` export the winmm proxy calls.</summary>
public static unsafe class Entry
{
    /// <summary>1 once `Start` has run.</summary>
    private static int s_started;

    /// <summary>The dev pipe, kept alive for the life of the process. Null unless the dev flag is on.</summary>
    private static PipeServer? s_pipe;

    /// <summary>Win32 `GetModuleHandleW`.</summary>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string name);

    /// <summary>Starts DDLib: log, state hook, mods, then the dev pipe if `ddlib.dev` exists. Runs once and never throws.</summary>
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
            var tracker = new CampaignTracker();
            var api = img.IsKnownBuild ? CreateApi(img, tracker) : null;
            if (api != null) StateHook.Install(img, tracker, bus, api.BeforeUpdate);
            else Log.Warn($"unknown game build 0x{img.Timestamp:X8}, hooks are off");

            var host = HostApi.Create(bus, () => StateHook.CurrentState, api);
            var mods = ModDiscovery.Find(gameRoot, ModDiscovery.WorkshopDir(gameRoot));
            var loaded = ModLoader.LoadAll(mods, host, bus);
            Log.Info($"{loaded} of {mods.Count} mods loaded");

            if (img.IsKnownBuild && File.Exists(Path.Combine(gameRoot, "ddlib.dev"))) StartDevPipe(img, tracker, api!);
        }
        catch (Exception ex)
        {
            Log.Error($"start threw {ex}");
        }
    }

    /// <summary>Makes the game API: rules, items and the roster hook, sharing one value store. Sets `GameApi.Current`.</summary>
    /// <param name="img">The game image. It must be the known build.</param>
    /// <param name="tracker">Campaign tracker the state hook feeds.</param>
    /// <returns>The API.</returns>
    private static GameApi CreateApi(GameImage img, CampaignTracker tracker)
    {
        var values = new GameValues();
        var roster = new RosterSlots();
        RosterHook.Install(img, roster);
        var api = new GameApi(Rules.Create(img, values, () => tracker.InCampaign), Items.Create(img, values, () => tracker.InCampaign), roster, values, Environment.CurrentManagedThreadId, () => tracker.InCampaign);
        GameApi.Current = api;
        return api;
    }

    /// <summary>Starts the dev pipe the MCP server talks to. Its requests run on the game thread each frame, through the swap hook.</summary>
    /// <param name="img">The game image. It must be the known build.</param>
    /// <param name="tracker">Campaign tracker the state hook feeds.</param>
    /// <param name="api">The game API.</param>
    private static void StartDevPipe(GameImage img, CampaignTracker tracker, GameApi api)
    {
        var queue = new CommandQueue(TimeSpan.FromSeconds(5));
        var live = new LiveGame(() => (AppState)StateHook.CurrentState, tracker, api, ModRegistry.Add("dev"));
        if (!SwapHook.Install(img, window =>
        {
            live.Tick(window);
            queue.Drain();
        })) return;
        s_pipe = new PipeServer(queue, r => DevCommands.Run(r, live));
        s_pipe.Start();
        Log.Info("dev pipe on");
    }
}
