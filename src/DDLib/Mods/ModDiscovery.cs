namespace DDLib.Mods;

/// <summary>A mod DLL found on disk.</summary>
/// <param name="ModFolder">The mod's folder, which holds the `ddlib` folder.</param>
/// <param name="ModName">DLL file name without `.dll`. Used as the log tag.</param>
/// <param name="DllPath">Full DLL path.</param>
/// <param name="FromWorkshop">True if it came from the Steam Workshop folder.</param>
public sealed record ModDll(string ModFolder, string ModName, string DllPath, bool FromWorkshop);

/// <summary>Finds mod DLLs in `mods\*\ddlib\*.dll` and the Workshop folder.</summary>
public static class ModDiscovery
{
    /// <summary>Gets the game's Workshop folder in the same Steam library.</summary>
    /// <param name="gameRoot">The game folder, `steamapps\common\DarkestDungeon`.</param>
    /// <returns>`steamapps\workshop\content\262060`, or null if it does not exist.</returns>
    public static string? WorkshopDir(string gameRoot)
    {
        var dir = Path.GetFullPath(Path.Combine(gameRoot, "..", "..", "workshop", "content", "262060"));
        return Directory.Exists(dir) ? dir : null;
    }

    /// <summary>Finds every mod DLL. Local mods come first, then Workshop mods, each sorted by folder name.</summary>
    /// <param name="gameRoot">The game folder.</param>
    /// <param name="workshopDir">The Workshop folder, or null.</param>
    /// <returns>The mods. When two DLLs share a file name, only the first is kept, so a local copy beats a Workshop one.</returns>
    public static IReadOnlyList<ModDll> Find(string gameRoot, string? workshopDir)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = Scan(Path.Combine(gameRoot, "mods"), false);
        if (workshopDir != null) found = found.Concat(Scan(workshopDir, true));
        return [.. found.Where(m => seen.Add(Path.GetFileName(m.DllPath)))];
    }

    /// <summary>Lists `*\ddlib\*.dll` under one folder, sorted by mod folder name. A folder that cannot be read is logged and skipped.</summary>
    /// <param name="root">Folder holding mod folders.</param>
    /// <param name="fromWorkshop">Value for `FromWorkshop`.</param>
    /// <returns>The mods found. None if `root` is missing or cannot be read.</returns>
    private static IEnumerable<ModDll> Scan(string root, bool fromWorkshop)
    {
        if (!Directory.Exists(root)) return [];
        return TryList(root, Directory.GetDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .SelectMany(folder =>
            {
                var ddlib = Path.Combine(folder, "ddlib");
                if (!Directory.Exists(ddlib)) return [];
                return TryList(ddlib, d => Directory.GetFiles(d, "*.dll"))
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .Select(dll => new ModDll(folder, Path.GetFileNameWithoutExtension(dll), dll, fromWorkshop));
            });
    }

    /// <summary>Runs a folder listing. If it throws, logs a warning and returns nothing.</summary>
    /// <param name="dir">The folder to list.</param>
    /// <param name="list">The listing to run on `dir`.</param>
    /// <returns>The listing, or none if it failed.</returns>
    private static string[] TryList(string dir, Func<string, string[]> list)
    {
        try
        {
            return list(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"skipping unreadable folder {dir}: {ex.Message}");
            return [];
        }
    }
}
