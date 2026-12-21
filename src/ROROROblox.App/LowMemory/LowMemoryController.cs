using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ROROROblox.Core;
using ROROROblox.Core.Diagnostics;
using ROROROblox.Core.LowMemory;

namespace ROROROblox.App.LowMemory;

/// <summary>One account as low-memory mode sees it.</summary>
internal sealed record LowMemoryAccount(Guid Id, bool IsMain, bool Blocked);

/// <summary>Sets a client's CPU priority. A seam, so tests never touch a process.</summary>
internal interface IProcessPriority
{
    /// <summary>False when Windows or the client refused.</summary>
    bool Set(int pid, bool background);
}

internal sealed class Win32ProcessPriority : IProcessPriority
{
    public bool Set(int pid, bool background)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.PriorityClass = background ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return false;
        }
    }
}

/// <summary>
/// Low-memory mode: a low frame rate for alts, less CPU priority for the ones in the background, and,
/// if the person asked for it, a restart of an alt that grew too big while nobody was using it.
/// </summary>
internal sealed class LowMemoryController(
    IAltDeckSettings settings,
    IFramerateCapReader framerate,
    IRobloxProcessTracker tracker,
    IForegroundWindowProbe foreground,
    IMemoryWatchdog watchdog,
    IActivityMonitor activity,
    IProcessPriority priority,
    Func<IReadOnlyList<LowMemoryAccount>> accounts,
    Func<Guid, Task<bool>> restart,
    TimeProvider time,
    ILogger log) : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    private readonly Dictionary<int, bool> _background = [];
    private readonly Dictionary<Guid, DateTimeOffset> _restarted = [];
    private readonly SemaphoreSlim _busy = new(1, 1);
    private ITimer? _timer;

    /// <summary>The switch as last read. For a check that cannot wait on a file.</summary>
    public bool IsOn { get; private set; }

    public void Start() => _timer ??= time.CreateTimer(_ => _ = TickAsync(), null, TimeSpan.FromSeconds(1), Every);

    /// <summary>The frame-rate cap this launch should use.</summary>
    public async Task<int?> FpsCapForAsync(bool isMain, int? accountCap)
    {
        try
        {
            var inFile = await framerate.ReadFramerateCapAsync().ConfigureAwait(false);
            var own = await settings.GetOwnFpsAsync().ConfigureAwait(false);
            if (LowMemoryRules.IsOwnChoice(inFile) && inFile != own)
            {
                own = inFile;
                await settings.SetOwnFpsAsync(own).ConfigureAwait(false);
            }

            return LowMemoryRules.FpsCap(
                await settings.GetLowMemoryModeAsync().ConfigureAwait(false),
                await settings.GetLowMemoryAltFpsAsync().ConfigureAwait(false),
                isMain, accountCap, inFile, own);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not work out the frame-rate cap; launching with the account's own.");
            return accountCap;
        }
    }

    internal async Task TickAsync()
    {
        if (!_busy.Wait(0))
        {
            return; // the last round, or a restart it started, is still running
        }

        try
        {
            IsOn = await settings.GetLowMemoryModeAsync().ConfigureAwait(false);
            var attached = tracker.Attached;
            var all = accounts();
            int? front = foreground.TryGetForegroundPid(out var pid) ? pid : null;

            ApplyPriorities(all, attached, front);
            if (IsOn && await settings.GetAutoRestartAltsAsync().ConfigureAwait(false))
            {
                await RestartOneAsync(all, attached, front).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Low-memory mode's check failed; it runs again shortly.");
        }
        finally
        {
            _busy.Release();
        }
    }

    private void ApplyPriorities(IReadOnlyList<LowMemoryAccount> all, IReadOnlyDictionary<Guid, TrackedProcess> attached, int? front)
    {
        var running = new Dictionary<int, bool>();
        foreach (var account in all)
        {
            if (attached.TryGetValue(account.Id, out var client))
            {
                running[client.Pid] = account.IsMain;
            }
        }

        foreach (var gone in _background.Keys.Except(running.Keys).ToList())
        {
            _background.Remove(gone);
        }

        foreach (var (pid, isMain) in running)
        {
            var wanted = LowMemoryRules.RunsInBackground(IsOn, isMain, pid == front);
            if (_background.GetValueOrDefault(pid) == wanted)
            {
                continue; // a client we have not touched is at Windows' normal priority already
            }

            _background[pid] = wanted; // a refusal is remembered too, or it would be retried every five seconds
            if (!priority.Set(pid, wanted))
            {
                log.LogInformation("Windows refused a CPU priority change for Roblox client {Pid}.", pid);
            }
        }
    }

    private async Task RestartOneAsync(IReadOnlyList<LowMemoryAccount> all, IReadOnlyDictionary<Guid, TrackedProcess> attached, int? front)
    {
        var overCap = watchdog.GetSnapshot().Accounts.Where(a => a is { ReadOk: true, OverCap: true }).Select(a => a.AccountId).ToHashSet();
        if (overCap.Count == 0)
        {
            return;
        }

        var used = activity.GetSnapshot().ToDictionary(a => a.AccountId, a => a.SinceActivity);
        var now = time.GetUtcNow();
        var next = all.Where(a => attached.ContainsKey(a.Id))
            .Select(a => new RestartCandidate(
                a.Id, overCap.Contains(a.Id), a.IsMain, attached[a.Id].Pid == front, a.Blocked,
                used.GetValueOrDefault(a.Id), // not known counts as just used
                _restarted.TryGetValue(a.Id, out var last) ? last : null))
            .FirstOrDefault(c => LowMemoryRules.ShouldRestart(c, now));
        if (next is null)
        {
            return;
        }

        _restarted[next.Id] = now; // before the attempt, so a failing one is not repeated either
        log.LogInformation("Low-memory mode is restarting {AccountId}: it is over the memory cap and unused.", next.Id);
        await restart(next.Id).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _timer?.Dispose();
        foreach (var pid in _background.Where(b => b.Value).Select(b => b.Key))
        {
            priority.Set(pid, background: false); // clients outlive the app
        }
    }
}
