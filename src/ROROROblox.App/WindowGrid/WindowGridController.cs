using System.Windows.Input;
using Microsoft.Extensions.Logging;
using ROROROblox.App.Localization;
using ROROROblox.App.ViewModels;
using ROROROblox.Core;
using ROROROblox.Core.Diagnostics;
using ROROROblox.Core.WindowGrid;

namespace ROROROblox.App.WindowGrid;

/// <summary>The menu items behind the window grid, and the optional arrange after a launch.</summary>
internal sealed class WindowGridController : IDisposable
{
    private static readonly TimeSpan WindowWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan WindowPoll = TimeSpan.FromSeconds(1);

    private readonly RobloxWindowArranger _arranger;
    private readonly IRobloxWindows _windows;
    private readonly IRobloxProcessTracker _tracker;
    private readonly IAltDeckSettings _settings;
    private readonly Func<IReadOnlyList<(Guid Id, bool IsMain)>> _accounts;
    private readonly Action<string> _say;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly ILogger _log;
    private CancellationTokenSource? _pending;

    public WindowGridController(
        RobloxWindowArranger arranger,
        IRobloxWindows windows,
        IRobloxProcessTracker tracker,
        IAltDeckSettings settings,
        Func<IReadOnlyList<(Guid Id, bool IsMain)>> accounts,
        Action<string> say,
        ILogger log,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        (_arranger, _windows, _tracker, _settings, _accounts, _say, _log) = (arranger, windows, tracker, settings, accounts, say, log);
        _delay = delay ?? Task.Delay;
        SideBySideCommand = new RelayCommand(() => _ = ArrangeAsync(GridMode.SideBySide));
        GridCommand = new RelayCommand(() => _ = ArrangeAsync(GridMode.Grid));
        MainPlusSmallCommand = new RelayCommand(() => _ = ArrangeAsync(GridMode.MainPlusSmall));
        ArrangeLastCommand = new RelayCommand(() => _ = ArrangeAsync(null));
        PutBackCommand = new RelayCommand(() => _ = PutBackAsync());
        _tracker.ProcessAttached += OnAttached;
    }

    public ICommand SideBySideCommand { get; }
    public ICommand GridCommand { get; }
    public ICommand MainPlusSmallCommand { get; }

    /// <summary>The tray's one click: whichever layout was used last.</summary>
    public ICommand ArrangeLastCommand { get; }
    public ICommand PutBackCommand { get; }

    /// <summary>Arranges now. A null mode means the last one used.</summary>
    internal async Task ArrangeAsync(GridMode? mode)
    {
        try
        {
            if (mode is { } picked)
            {
                await _settings.SetWindowGridModeAsync(picked).ConfigureAwait(false);
            }

            var layout = mode ?? await _settings.GetWindowGridModeAsync().ConfigureAwait(false);
            var result = await _arranger.ArrangeAsync(layout, PidsInOrder()).ConfigureAwait(false);
            if (result.FullScreen > 0)
            {
                _say(Loc.Get("WindowGrid_FullScreenSkipped"));
            }
            else if (result.Arranged == 0)
            {
                _say(Loc.Get("WindowGrid_NothingToArrange"));
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Arranging the Roblox windows failed.");
        }
    }

    private async Task PutBackAsync()
    {
        try
        {
            if (await _arranger.PutBackAsync().ConfigureAwait(false) == 0)
            {
                _say(Loc.Get("WindowGrid_NothingToPutBack"));
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Putting the Roblox windows back failed.");
        }
    }

    /// <summary>The tracked clients, main account first, then in the order of the account list.</summary>
    private List<int> PidsInOrder()
    {
        var attached = _tracker.Attached;
        return _accounts()
            .Where(a => attached.ContainsKey(a.Id))
            .OrderByDescending(a => a.IsMain)
            .Select(a => attached[a.Id].Pid)
            .ToList();
    }

    private void OnAttached(object? sender, RobloxProcessEventArgs e)
    {
        // A burst of launches arranges once, after the last one.
        var mine = new CancellationTokenSource();
        Interlocked.Exchange(ref _pending, mine)?.Cancel();
        _ = ArrangeAfterLaunchAsync(e.Pid, mine.Token);
    }

    internal async Task ArrangeAfterLaunchAsync(int pid, CancellationToken cancel)
    {
        try
        {
            if (!await _settings.GetArrangeAfterLaunchAsync().ConfigureAwait(false))
            {
                return;
            }

            for (var waited = TimeSpan.Zero; _windows.Find(pid) == 0; waited += WindowPoll)
            {
                if (waited >= WindowWait)
                {
                    return;
                }

                await _delay(WindowPoll, cancel).ConfigureAwait(false);
            }

            await _delay(TimeSpan.FromSeconds(3), cancel).ConfigureAwait(false); // Roblox sizes its own window first
            await _arranger.ArrangeAsync(await _settings.GetWindowGridModeAsync().ConfigureAwait(false), PidsInOrder()).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A newer launch took over.
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Arranging after a launch failed.");
        }
    }

    public void Dispose()
    {
        _tracker.ProcessAttached -= OnAttached;
        Interlocked.Exchange(ref _pending, null)?.Cancel();
    }
}
