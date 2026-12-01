using System.Runtime.InteropServices;

namespace DDLib.Mods;

/// <summary>Loads mod DLLs and calls their `ddlib_mod_init`. A broken mod is logged and skipped.</summary>
public static unsafe class ModLoader
{
    /// <summary>Name of the export every mod must have.</summary>
    public const string InitExport = "ddlib_mod_init";

    /// <summary>Loads each mod in order.</summary>
    /// <param name="mods">Mods from `ModDiscovery.Find`.</param>
    /// <param name="host">Host table to pass to each mod.</param>
    /// <param name="bus">Bus to clean up when a mod fails.</param>
    /// <returns>How many mods initialized.</returns>
    public static int LoadAll(IReadOnlyList<ModDll> mods, DDLibHost* host, EventBus bus)
    {
        var count = 0;
        foreach (var mod in mods)
        {
            try
            {
                if (Load(mod, host, bus)) count++;
            }
            catch (Exception ex)
            {
                Log.Error($"{mod.DllPath}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        return count;
    }

    /// <summary>Loads one mod.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="host">Host table.</param>
    /// <param name="bus">Bus to clean up on failure.</param>
    /// <returns>True if it initialized.</returns>
    private static bool Load(ModDll mod, DDLibHost* host, EventBus bus)
    {
        if (!NativeLibrary.TryLoad(mod.DllPath, out var lib))
        {
            Log.Error($"could not load {mod.DllPath}");
            return false;
        }
        if (!NativeLibrary.TryGetExport(lib, InitExport, out var init))
        {
            Log.Error($"{mod.DllPath} has no {InitExport} export");
            NativeLibrary.Free(lib);
            return false;
        }

        var handle = ModRegistry.Add(mod.ModName);
        var result = ((delegate* unmanaged<DDLibHost*, nint, int>)init)(host, handle);
        if (result != 0)
        {
            bus.RemoveMod(handle);
            Log.Error($"{mod.DllPath}: {InitExport} returned {result}, mod disabled");
            return false;
        }
        Log.Info($"loaded {mod.ModName} from {(mod.FromWorkshop ? "workshop" : "local")}");
        return true;
    }
}
