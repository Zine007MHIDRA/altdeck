using ROROROblox.Core.WindowGrid;

namespace ROROROblox.App.WindowGrid;

/// <summary>Where a window was, in the form Windows needs to put it back.</summary>
internal sealed record WindowState(GridRect Normal, bool Minimized, bool Maximized);

/// <summary>The few window operations the grid needs. A seam, so the rules are tested without Roblox.</summary>
internal interface IRobloxWindows
{
    /// <summary>The process's main window, or zero while it has none.</summary>
    nint Find(int pid);

    /// <summary>True when the window has no title bar: Roblox's own full screen. It is left alone.</summary>
    bool IsFullScreen(nint window);

    WindowState? Read(nint window);

    /// <summary>Usable area, without the taskbar, of the screen the window is on.</summary>
    GridRect WorkArea(nint window);

    /// <summary>Asks for a position, on top of the other windows but without taking the keyboard.</summary>
    void Place(nint window, GridRect visible);

    /// <summary>The visible edge of the window, without the invisible resize border.</summary>
    GridRect? VisibleBounds(nint window);

    void Restore(nint window, WindowState state);
}
