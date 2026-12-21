using Microsoft.Win32;
using ROROROblox.Core;

namespace ROROROblox.App.Startup;

/// <summary>
/// Run on login, through the current user's Run key, for an unpackaged build.
/// </summary>
internal sealed class StartupRegistration : IStartupRegistration
{
    private const string DefaultRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal const string ValueName = "AltDeck";

    /// <summary>Pre-eb579ed (2026-05-06). Read and cleared, never written.</summary>
    // No old names here on purpose. "RORORO" and "ROROROblox" belong to a real RoRoRo install,
    // which this app must never read as its own or delete.

    private readonly string _runKeyPath;

    /// <summary>
    /// Under a data-folder override the Run key is never touched, so the toggle keeps its own
    /// in-memory state (starts off) instead of lying or showing the owner's real value.
    /// </summary>
    private bool _shadowEnabled;

    public StartupRegistration() : this(DefaultRunKeyPath)
    {
    }

    /// <summary>
    /// Seam for tests. The key path is injectable so the suite can exercise real registry
    /// behaviour against a scratch key — a test that wrote to the live Run key would install the
    /// very autostart entry this class exists to manage.
    /// </summary>
    internal StartupRegistration(string runKeyPath) => _runKeyPath = runKeyPath;

    /// <summary>True if EITHER name is present — a pre-rename value still launches the app.</summary>
    public bool IsEnabled()
    {
        if (!AppDataRoot.MachineWideRegistrationsAllowed) return _shadowEnabled;
        using var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: false);
        if (key is null) return false;
        return key.GetValue(ValueName) is not null;
    }

    /// <summary>
    /// Writes the current name and clears the legacy one, so enabling collapses a stranded
    /// pre-rename user to a single entry instead of leaving the app launching twice.
    /// </summary>
    public void Enable()
    {
        if (!AppDataRoot.MachineWideRegistrationsAllowed)
        {
            _shadowEnabled = true;
            return;
        }
        var exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine executable path.");
        using var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(_runKeyPath);
        key.SetValue(ValueName, $"\"{exePath}\"");
    }

    /// <summary>Clears both names. Off has to mean off, whichever era wrote the value.</summary>
    public void Disable()
    {
        if (!AppDataRoot.MachineWideRegistrationsAllowed)
        {
            _shadowEnabled = false;
            return;
        }
        using var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, writable: true);
        if (key is null) return;
        key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
