using System.Diagnostics;
using System.Runtime.InteropServices;
using ROROROblox.Core.WindowGrid;

namespace ROROROblox.App.WindowGrid;

/// <summary>
/// The real window calls. Moves and resizes only: nothing is sent to Roblox, and every call is
/// asynchronous so a frozen client cannot freeze AltDeck.
/// </summary>
internal sealed class Win32RobloxWindows : IRobloxWindows
{
    private const int GwlStyle = -16;
    private const long WsCaption = 0x00C00000;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpAsyncWindowPos = 0x4000;
    private const uint WpfAsyncWindowPlacement = 0x0004;
    private const uint WpfRestoreToMaximized = 0x0002;
    private const int SwShowMaximized = 3;
    private const int SwShowNoActivate = 4;
    private const int SwShowMinNoActive = 7;
    private const uint MonitorDefaultToNearest = 2;
    private const int DwmwaExtendedFrameBounds = 9;
    private const int LargestRealBorder = 32;

    public nint Find(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited ? 0 : process.MainWindowHandle;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return 0; // gone, or not ours to look at
        }
    }

    public bool IsFullScreen(nint window) => (GetWindowLongPtrW(window, GwlStyle) & WsCaption) != WsCaption;

    public WindowState? Read(nint window)
    {
        var placement = NewPlacement();
        if (!GetWindowPlacement(window, ref placement))
        {
            return null;
        }

        var minimized = IsIconic(window);
        var maximized = IsZoomed(window) || (minimized && (placement.Flags & WpfRestoreToMaximized) != 0);
        return new WindowState(FromRect(placement.Normal), minimized, maximized);
    }

    public GridRect WorkArea(nint window)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(MonitorFromWindow(window, MonitorDefaultToNearest), ref info) ? FromRect(info.Work) : default;
    }

    public void Place(nint window, GridRect visible)
    {
        if (IsIconic(window) || IsZoomed(window))
        {
            ShowWindowAsync(window, SwShowNoActivate);
        }

        // Windows draws an invisible resize border around the visible window. Grow the request by it,
        // or neighbours end up with a gap between them.
        var (left, top, right, bottom) = Border(window);
        SetWindowPos(window, 0, visible.X - left, visible.Y - top,
            visible.Width + left + right, visible.Height + top + bottom, SwpNoActivate | SwpAsyncWindowPos);
    }

    public GridRect? VisibleBounds(nint window)
    {
        if (DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out var frame, Marshal.SizeOf<Rect>()) == 0)
        {
            return FromRect(frame);
        }

        return GetWindowRect(window, out var outer) ? FromRect(outer) : null;
    }

    public void Restore(nint window, WindowState state)
    {
        var placement = NewPlacement();
        if (!GetWindowPlacement(window, ref placement))
        {
            return;
        }

        placement.Flags = WpfAsyncWindowPlacement | (state is { Minimized: true, Maximized: true } ? WpfRestoreToMaximized : 0);
        placement.ShowCommand = state.Minimized ? SwShowMinNoActive : state.Maximized ? SwShowMaximized : SwShowNoActivate;
        placement.Normal = new Rect
        {
            Left = state.Normal.X, Top = state.Normal.Y, Right = state.Normal.Right, Bottom = state.Normal.Bottom,
        };
        SetWindowPlacement(window, ref placement);
    }

    private static (int Left, int Top, int Right, int Bottom) Border(nint window)
    {
        if (IsIconic(window)
            || !GetWindowRect(window, out var outer)
            || DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out var frame, Marshal.SizeOf<Rect>()) != 0)
        {
            return default;
        }

        var border = (Left: frame.Left - outer.Left, Top: frame.Top - outer.Top, Right: outer.Right - frame.Right, Bottom: outer.Bottom - frame.Bottom);
        // Screens with different scaling can report the two in different units. A wild answer means
        // that happened, and no border is better than a wrong one.
        return new[] { border.Left, border.Top, border.Right, border.Bottom }.All(b => b is >= 0 and <= LargestRealBorder) ? border : default;
    }

    private static Placement NewPlacement() => new() { Length = Marshal.SizeOf<Placement>() };

    private static GridRect FromRect(Rect r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public int Length;
        public uint Flags;
        public int ShowCommand;
        public Point MinPosition;
        public Point MaxPosition;
        public Rect Normal;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern nint GetWindowLongPtrW(nint window, int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(nint window, ref Placement placement);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPlacement(nint window, ref Placement placement);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindowAsync(nint window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect value, int size);
}
