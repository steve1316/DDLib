using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using DDLib.Mods;
using Xunit;

namespace DDLib.Tests;

/// <summary>Tests for `ModDiscovery`, on a fake Steam library in a temp folder.</summary>
public sealed class ModDiscoveryTests : IDisposable
{
    /// <summary>Fake `steamapps` folder.</summary>
    private readonly string _steamapps = Directory.CreateTempSubdirectory("ddlib_disc_").FullName;

    /// <summary>Fake game root.</summary>
    private string GameRoot => Path.Combine(_steamapps, "common", "DarkestDungeon");

    /// <summary>Fake Workshop folder for the game.</summary>
    private string Workshop => Path.Combine(_steamapps, "workshop", "content", "262060");

    /// <summary>Log for this test.</summary>
    private readonly TestLog _log = new();

    /// <summary>Deletes the temp folder and cleans up the log.</summary>
    public void Dispose()
    {
        Directory.Delete(_steamapps, true);
        _log.Dispose();
    }

    /// <summary>Makes an empty file, creating its folders.</summary>
    /// <param name="parts">Path parts.</param>
    /// <returns>Full path.</returns>
    private static string Touch(params string[] parts)
    {
        var path = Path.Combine(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    /// <summary>A local DLL beats a Workshop DLL of the same name. Local mods come first.</summary>
    [Fact]
    public void Find_LocalAndWorkshop_LocalWinsOnSameName()
    {
        var local = Touch(GameRoot, "mods", "my_mod", "ddlib", "Shared.dll");
        Touch(Workshop, "111", "ddlib", "shared.DLL");
        var other = Touch(Workshop, "222", "ddlib", "other.dll");

        var mods = ModDiscovery.Find(GameRoot, Workshop);

        Assert.Equal([local, other], mods.Select(m => m.DllPath));
        Assert.False(mods[0].FromWorkshop);
        Assert.True(mods[1].FromWorkshop);
        Assert.Equal("Shared", mods[0].ModName);
        Assert.Equal(Path.Combine(GameRoot, "mods", "my_mod"), mods[0].ModFolder);
    }

    /// <summary>No Workshop folder means local mods only.</summary>
    [Fact]
    public void Find_NoWorkshopDir_ReturnsLocalOnly()
    {
        var b = Touch(GameRoot, "mods", "b_mod", "ddlib", "b.dll");
        var a = Touch(GameRoot, "mods", "a_mod", "ddlib", "a.dll");

        var mods = ModDiscovery.Find(GameRoot, null);

        Assert.Equal([a, b], mods.Select(m => m.DllPath));
    }

    /// <summary>Only DLLs directly in a mod's `ddlib` folder count.</summary>
    [Fact]
    public void Find_IgnoresDllsOutsideDdlibFolder()
    {
        Touch(GameRoot, "mods", "m", "loose.dll");
        Touch(GameRoot, "mods", "m", "ddlib", "deeper", "nested.dll");
        Touch(GameRoot, "mods", "m", "ddlib", "notes.txt");
        var good = Touch(GameRoot, "mods", "m", "ddlib", "good.dll");

        var mods = ModDiscovery.Find(GameRoot, null);

        Assert.Equal([good], mods.Select(m => m.DllPath));
    }

    /// <summary>A missing `mods` folder gives no mods and no error.</summary>
    [Fact]
    public void Find_NoModsFolder_ReturnsEmpty()
    {
        Assert.Empty(ModDiscovery.Find(GameRoot, null));
    }

    /// <summary>The Workshop folder is two levels up from the game root, or null if missing.</summary>
    [Fact]
    public void WorkshopDir_DerivedFromGameRoot()
    {
        Directory.CreateDirectory(GameRoot);
        Assert.Null(ModDiscovery.WorkshopDir(GameRoot));

        Directory.CreateDirectory(Workshop);
        Assert.Equal(Workshop, ModDiscovery.WorkshopDir(GameRoot));
    }

    /// <summary>Adds or removes a rule that stops the current user from listing a folder.</summary>
    /// <param name="dir">The folder.</param>
    /// <param name="deny">True to add the rule, false to remove it.</param>
    [SupportedOSPlatform("windows")]
    private static void DenyList(string dir, bool deny)
    {
        var info = new DirectoryInfo(dir);
        var acl = info.GetAccessControl();
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        if (deny) acl.AddAccessRule(rule);
        else acl.RemoveAccessRule(rule);
        info.SetAccessControl(acl);
    }

    /// <summary>An unreadable mod folder or Workshop folder is logged and skipped. The other mods still load.</summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void Find_UnreadableFolder_SkipsItAndKeepsOthers()
    {
        var good = Touch(GameRoot, "mods", "a_mod", "ddlib", "a.dll");
        var bad = Path.GetDirectoryName(Touch(GameRoot, "mods", "b_mod", "ddlib", "b.dll"))!;
        Touch(Workshop, "111", "ddlib", "w.dll");
        DenyList(bad, true);
        DenyList(Workshop, true);
        try
        {
            var mods = ModDiscovery.Find(GameRoot, Workshop);

            Assert.Equal([good], mods.Select(m => m.DllPath));
            Assert.Contains("b_mod", _log.Text);
            Assert.Contains("262060", _log.Text);
        }
        finally
        {
            DenyList(bad, false);
            DenyList(Workshop, false);
        }
    }
}
