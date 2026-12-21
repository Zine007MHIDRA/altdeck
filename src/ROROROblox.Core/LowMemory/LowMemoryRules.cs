namespace ROROROblox.Core.LowMemory;

/// <summary>What low-memory mode decides. Pure: nothing here touches a process or a file.</summary>
public static class LowMemoryRules
{
    public const int DefaultAltFps = 20;

    /// <summary>The lowest cap Roblox's own menu offers. Anything under it came from a tool like this one.</summary>
    public const int LowestRobloxFps = 60;

    /// <summary>An alt is restarted by itself at most this often.</summary>
    public static readonly TimeSpan MinBetweenRestarts = TimeSpan.FromHours(3);

    /// <summary>Nobody has touched the alt for this long before it may be restarted.</summary>
    public static readonly TimeSpan UnusedBeforeRestart = TimeSpan.FromMinutes(10);

    public static int ClampAltFps(int fps) => Math.Clamp(fps, FpsPresets.MinCustom, LowestRobloxFps);

    /// <summary>
    /// The cap to launch with, or null to leave Roblox's setting alone.
    /// <para>
    /// Every Roblox client shares one settings file, so an alt's low cap stays in it. An account with no
    /// cap of its own would start at that low cap. When the file holds one, the person's own value is
    /// written back instead.
    /// </para>
    /// </summary>
    public static int? FpsCap(bool lowMemory, int altFps, bool isMain, int? accountCap, int? inFile, int? ownRemembered)
    {
        if (lowMemory && !isMain)
        {
            return Math.Min(accountCap ?? altFps, ClampAltFps(altFps));
        }

        return accountCap ?? (IsToolCap(inFile) ? ownRemembered ?? LowestRobloxFps : null);
    }

    /// <summary>The value in the file is the person's own choice, worth remembering.</summary>
    public static bool IsOwnChoice(int? inFile) => inFile >= LowestRobloxFps;

    private static bool IsToolCap(int? inFile) => inFile is > 0 and < LowestRobloxFps;

    /// <summary>Whether this client should run at lower CPU priority: an alt that is not the window in front.</summary>
    public static bool RunsInBackground(bool lowMemory, bool isMain, bool isForeground) => lowMemory && !isMain && !isForeground;

    public static bool ShouldRestart(RestartCandidate alt, DateTimeOffset now) =>
        alt is { OverCap: true, IsMain: false, IsForeground: false, Blocked: false }
        && alt.SinceUsed >= UnusedBeforeRestart
        && (alt.LastRestart is not { } last || now - last >= MinBetweenRestarts);
}

/// <param name="Blocked">Launching, stopped at a human check, signed out, or set to ask before joining.</param>
public sealed record RestartCandidate(
    Guid Id, bool OverCap, bool IsMain, bool IsForeground, bool Blocked, TimeSpan SinceUsed, DateTimeOffset? LastRestart);

/// <summary>Reads the frame-rate cap saved in Roblox's settings file.</summary>
public interface IFramerateCapReader
{
    /// <summary>The saved cap, or null when there is none or the file cannot be read.</summary>
    Task<int?> ReadFramerateCapAsync();
}
