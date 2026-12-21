using ROROROblox.Core.WindowGrid;

namespace ROROROblox.App.WindowGrid;

/// <summary>What one "Arrange windows" did.</summary>
internal readonly record struct ArrangeResult(int Arranged, int FullScreen);

/// <summary>
/// Puts the Roblox windows into a layout, and back where they were.
/// <para>
/// Roblox's smallest window size is measured, not assumed: if a window comes out bigger than it was
/// asked to be, that is its minimum, and the layout is worked out once more with it.
/// </para>
/// </summary>
internal sealed class RobloxWindowArranger(IRobloxWindows windows, Func<TimeSpan, Task>? delay = null)
{
    /// <summary>A starting guess that a first arrange corrects. Low, so a smaller real minimum is found too.</summary>
    internal const int AssumedMinWidth = 480;
    internal const int AssumedMinHeight = 360;

    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

    private readonly Func<TimeSpan, Task> _delay = delay ?? (span => Task.Delay(span));
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<nint, (int Pid, WindowState State)> _before = [];

    private int _minWidth = AssumedMinWidth;
    private int _minHeight = AssumedMinHeight;

    /// <summary>Arranges these clients' windows. The first pid is the main window.</summary>
    public async Task<ArrangeResult> ArrangeAsync(GridMode mode, IReadOnlyList<int> pids)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var found = pids.Select(pid => (Pid: pid, Window: windows.Find(pid))).Where(w => w.Window != 0).ToList();
            var fullScreen = found.RemoveAll(w => windows.IsFullScreen(w.Window));
            if (found.Count == 0)
            {
                return new ArrangeResult(0, fullScreen);
            }

            foreach (var (pid, window) in found)
            {
                // Only the first time, so arranging twice still goes back to where the user had it.
                // Windows reuses handles, so a remembered one counts only for the same process.
                if ((!_before.TryGetValue(window, out var known) || known.Pid != pid) && windows.Read(window) is { } state)
                {
                    _before[window] = (pid, state);
                }
            }

            var area = windows.WorkArea(found[0].Window);
            var asked = Place(mode, found, area);
            await _delay(Settle).ConfigureAwait(false);
            if (LearnMinimum(found, asked))
            {
                Place(mode, found, area);
            }

            return new ArrangeResult(found.Count, fullScreen);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Puts every window still open back where it was before the first arrange. Returns how many.</summary>
    public async Task<int> PutBackAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var restored = 0;
            foreach (var (window, (pid, state)) in _before)
            {
                if (windows.Find(pid) == window)
                {
                    windows.Restore(window, state);
                    restored++;
                }
            }

            _before.Clear();
            return restored;
        }
        finally
        {
            _gate.Release();
        }
    }

    private IReadOnlyList<GridRect> Place(GridMode mode, List<(int Pid, nint Window)> found, GridRect area)
    {
        var rects = GridLayout.Arrange(mode, found.Count, area, _minWidth, _minHeight);
        for (var i = 0; i < rects.Count; i++)
        {
            windows.Place(found[i].Window, rects[i]); // in order, so a later window overlaps an earlier one
        }

        return rects;
    }

    private bool LearnMinimum(List<(int Pid, nint Window)> found, IReadOnlyList<GridRect> asked)
    {
        var learned = false;
        for (var i = 0; i < asked.Count; i++)
        {
            if (windows.VisibleBounds(found[i].Window) is not { } got)
            {
                continue;
            }

            if (got.Width > asked[i].Width + 2 && got.Width > _minWidth)
            {
                (_minWidth, learned) = (got.Width, true);
            }

            if (got.Height > asked[i].Height + 2 && got.Height > _minHeight)
            {
                (_minHeight, learned) = (got.Height, true);
            }
        }

        return learned;
    }
}
