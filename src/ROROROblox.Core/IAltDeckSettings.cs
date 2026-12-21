using ROROROblox.Core.WindowGrid;

namespace ROROROblox.Core;

/// <summary>
/// The settings AltDeck adds. They live in the same <c>settings.json</c>, behind their own interface
/// so RoRoRo's <see cref="IAppSettings"/> and everything that fakes it stay as they were.
/// </summary>
public interface IAltDeckSettings
{
    /// <summary>The layout "Arrange windows" used last.</summary>
    Task<GridMode> GetWindowGridModeAsync();
    Task SetWindowGridModeAsync(GridMode mode);

    /// <summary>Arrange the Roblox windows by itself once a launched one is up. Off by default.</summary>
    Task<bool> GetArrangeAfterLaunchAsync();
    Task SetArrangeAfterLaunchAsync(bool enabled);

    /// <summary>Low-memory mode. Off by default.</summary>
    Task<bool> GetLowMemoryModeAsync();
    Task SetLowMemoryModeAsync(bool enabled);

    /// <summary>The frame-rate cap alts launch with in low-memory mode.</summary>
    Task<int> GetLowMemoryAltFpsAsync();
    Task SetLowMemoryAltFpsAsync(int fps);

    /// <summary>Let low-memory mode restart an alt that grew too big. Off by default.</summary>
    Task<bool> GetAutoRestartAltsAsync();
    Task SetAutoRestartAltsAsync(bool enabled);

    /// <summary>The person's own Roblox frame-rate cap, remembered so an alt's low one never replaces it.</summary>
    Task<int?> GetOwnFpsAsync();
    Task SetOwnFpsAsync(int? fps);

    /// <summary>Tap Space in chosen accounts before Roblox disconnects them for being idle. Off by default.</summary>
    Task<bool> GetKeepActiveAsync();
    Task SetKeepActiveAsync(bool enabled);

    /// <summary>The ids of the accounts to keep active.</summary>
    Task<IReadOnlyCollection<string>> GetKeepActiveAccountsAsync();
    Task SetKeepActiveAccountsAsync(IReadOnlyCollection<string> accountIds);

    /// <summary>Per account (id in "N" form): minutes without input before Space is pressed. Missing means the default.</summary>
    Task<IReadOnlyDictionary<string, int>> GetKeepActiveMinutesAsync();
    Task SetKeepActiveMinutesAsync(IReadOnlyDictionary<string, int> minutes);

    /// <summary>Let the main account be rejoined too. Off by default.</summary>
    Task<bool> GetRejoinMainAsync();
    Task SetRejoinMainAsync(bool enabled);

    /// <summary>The saved private server each account goes back to: account id to server id.</summary>
    Task<IReadOnlyDictionary<string, string>> GetHomeServersAsync();
    Task SetHomeServersAsync(IReadOnlyDictionary<string, string> homes);
}
