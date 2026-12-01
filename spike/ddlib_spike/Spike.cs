using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DDLibSpike;

/// <summary>Spike: hooks two game functions.</summary>
public static unsafe class Spike
{
    /// <summary>Game build these addresses are for.</summary>
    private const uint GameTimestamp = 0x6ae4c882;

    /// <summary>Rules loader.</summary>
    private const int RulesLoadRva = 0x4f3f00;

    /// <summary>The `_Rules` object.</summary>
    private const int RulesRva = 0x2add250;

    /// <summary>`time_scale_combat` offset in `_Rules`.</summary>
    private const int TimeScaleCombatOffset = 0x75c;

    /// <summary>Roster cap function.</summary>
    private const int RosterMaxRva = 0x58b2e0;

    /// <summary>Rules loader start bytes.</summary>
    private static readonly byte[] RulesLoadBytes = [0x40, 0x55, 0x53, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48, 0x8D, 0x6C];

    /// <summary>Roster cap start bytes.</summary>
    private static readonly byte[] RosterMaxBytes = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x74, 0x24, 0x10];

    /// <summary>Log file next to the game exe.</summary>
    private static readonly string LogPath = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? ".", "ddlib_spike.log");

    /// <summary>Game image base.</summary>
    private static nint s_base;

    /// <summary>Original rules loader.</summary>
    private static delegate* unmanaged<nint, nint, nint, nint, nint> s_rulesLoadOrig;

    /// <summary>Original roster cap function.</summary>
    private static delegate* unmanaged<nint, uint> s_rosterMaxOrig;

    /// <summary>Last roster cap logged.</summary>
    private static uint s_lastRosterMax = uint.MaxValue;

    /// <summary>Win32 `GetModuleHandleW`.</summary>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string name);

    /// <summary>Writes a log line.</summary>
    /// <param name="message">The line.</param>
    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} [t{Environment.CurrentManagedThreadId}] {message}\n");
        }
        catch
        {
        }
    }

    /// <summary>Hooks one function and logs the result.</summary>
    /// <param name="name">Name for the log.</param>
    /// <param name="rva">Function RVA.</param>
    /// <param name="bytes">Bytes the function must start with.</param>
    /// <param name="detour">Our function.</param>
    /// <returns>A pointer that calls the original, or 0.</returns>
    private static nint Hook(string name, int rva, byte[] bytes, nint detour)
    {
        var orig = Detour.Install(s_base + rva, bytes, detour, out var error);
        Log(orig != 0 ? $"hooked {name}" : $"{name} hook FAILED: {error}");
        return orig;
    }

    /// <summary>Logs each rules load.</summary>
    /// <param name="self">`_Rules`.</param>
    /// <param name="a2">Unused.</param>
    /// <param name="a3">Unused.</param>
    /// <param name="a4">Unused.</param>
    /// <returns>Original result.</returns>
    [UnmanagedCallersOnly]
    private static nint RulesLoadDetour(nint self, nint a2, nint a3, nint a4)
    {
        var r = s_rulesLoadOrig(self, a2, a3, a4);
        try
        {
            var who = self == s_base + RulesRva ? "_Rules" : $"0x{self:X}";
            Log($"rules loader called on {who}, time_scale_combat = {*(float*)(s_base + RulesRva + TimeScaleCombatOffset)}");
        }
        catch
        {
        }
        return r;
    }

    /// <summary>Logs roster cap changes.</summary>
    /// <param name="self">`Roster::System`.</param>
    /// <returns>Roster cap.</returns>
    [UnmanagedCallersOnly]
    private static uint RosterMaxDetour(nint self)
    {
        var v = s_rosterMaxOrig(self);
        try
        {
            if (v != s_lastRosterMax)
            {
                s_lastRosterMax = v;
                Log($"GetRosterLimitMax = {v}");
            }
        }
        catch
        {
        }
        return v;
    }

    /// <summary>Entry point for the C proxy. Runs once.</summary>
    [UnmanagedCallersOnly(EntryPoint = "ddlib_start")]
    public static void Start()
    {
        try
        {
            Log($"=== spike start, process uptime {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:F0} ms");
            if (GetModuleHandleW("ddx.dll") != 0)
            {
                Log("ddx.dll is loaded: standing down, no hooks");
                return;
            }

            s_base = NativeLibrary.GetMainProgramHandle();
            var timestamp = *(uint*)(s_base + *(int*)(s_base + 0x3c) + 8);
            Log($"image base 0x{s_base:X}, PE timestamp 0x{timestamp:X8} ({(timestamp == GameTimestamp ? "match" : "MISMATCH")})");
            if (timestamp != GameTimestamp) return;

            Log($"_Rules vtable 0x{*(nint*)(s_base + RulesRva):X}, time_scale_combat now {*(float*)(s_base + RulesRva + TimeScaleCombatOffset)}");
            s_rulesLoadOrig = (delegate* unmanaged<nint, nint, nint, nint, nint>)Hook("rules loader", RulesLoadRva, RulesLoadBytes, (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&RulesLoadDetour);
            s_rosterMaxOrig = (delegate* unmanaged<nint, uint>)Hook("GetRosterLimitMax", RosterMaxRva, RosterMaxBytes, (nint)(delegate* unmanaged<nint, uint>)&RosterMaxDetour);
        }
        catch (Exception ex)
        {
            Log("start threw: " + ex);
        }
    }
}
