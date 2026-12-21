// Adapted from Ur AFK by 626 Labs LLC, commit c3b57dd (Apache 2.0; see THIRD-PARTY-NOTICES.txt). Changed for AltDeck.
// Copyright 2026 626Labs LLC. Licensed under the Apache License, Version 2.0 (LICENSE-APACHE-2.0.txt).
// Changed for AltDeck: runs inside the app instead of over the plugin pipe, waits while the person is
// using the PC, spaces its presses between accounts, lets each account have its own idle time, and has
// no random timing.
using Microsoft.Extensions.Logging;
using ROROROblox.Core;
using ROROROblox.Core.Diagnostics;

namespace ROROROblox.App.KeepActive;

/// <param name="Ready">Running and in no state where a key press would be wrong (launching, disconnected, at a human check).</param>
internal sealed record KeepActiveAccount(Guid Id, string Name, bool Ready);

internal enum TapResult
{
    Tapped,

    /// <summary>The account's window did not come to the front. Nothing was pressed.</summary>
    WrongWindow,

    /// <summary>Windows refused the key press.</summary>
    Refused,
}

/// <summary>What keep-active needs from Windows. A seam, so tests never move a window or press a key.</summary>
internal interface IKeepActiveDesktop
{
    /// <summary>The person is typing or clicking, is in a full-screen program, or the PC is locked.</summary>
    bool IsPersonBusy();

    /// <summary>Brings the window to the front, presses Space once if it really is in front, and goes back.</summary>
    TapResult Tap(int pid);
}

internal interface IKeepActiveNotice
{
    /// <summary>Shows the countdown. True when the person pressed F8 to skip.</summary>
    Task<bool> CountDownAsync(string accountName, int seconds);
}

/// <summary>
/// Keeps chosen accounts from being disconnected for being idle: after 15 minutes without input (or the
/// account's own choice) it taps Space once in that account's window. Off by default. Two accounts are
/// never done back to back: after a countdown, the next one waits <see cref="Gap"/>.
/// </summary>
internal sealed class KeepActiveService(
    IAltDeckSettings settings,
    IActivityMonitor activity,
    IRobloxProcessTracker tracker,
    IKeepActiveDesktop desktop,
    IKeepActiveNotice notice,
    Func<IReadOnlyList<KeepActiveAccount>> accounts,
    TimeProvider time,
    ILogger log) : IDisposable
{
    /// <summary>Roblox disconnects an idle account after 20 minutes.</summary>
    public static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(DefaultMinutes);

    public const int DefaultMinutes = 15;

    /// <summary>
    /// The idle times an account can choose. The longest leaves room before Roblox's 20 minutes for the
    /// gap behind two other accounts and the countdown.
    /// </summary>
    public static readonly IReadOnlyList<int> MinuteChoices = [5, 10, 15, 17];

    /// <summary>The quiet time after one account's countdown before another account's may start.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(45);

    public const int CountdownSeconds = 3;

    /// <summary>After a skip, or a try that did not work.</summary>
    public static readonly TimeSpan TryAgainAfter = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    private readonly Dictionary<Guid, DateTimeOffset> _notBefore = [];
    private readonly SemaphoreSlim _busy = new(1, 1);
    private volatile IReadOnlyCollection<string> _chosen = [];
    private volatile IReadOnlyDictionary<string, int> _minutes = new Dictionary<string, int>();
    private DateTimeOffset _quietUntil;
    private ITimer? _timer;
    private volatile bool _disposed;

    /// <summary>The switch in Settings, as last read.</summary>
    public bool IsOn { get; private set; }

    public bool IsChosen(Guid accountId) => _chosen.Contains(accountId.ToString("N"));

    /// <summary>Raised on the timer's thread each time Space was pressed for an account.</summary>
    public event Action<Guid, DateTimeOffset>? KeptActive;

    /// <summary>The account's idle time in minutes: its own choice, or 15. A value that is not a choice reads as the nearest one below it.</summary>
    public int MinutesFor(Guid accountId) =>
        _minutes.TryGetValue(accountId.ToString("N"), out var m) ? Choice(m) : DefaultMinutes;

    public TimeSpan IdleLimitFor(Guid accountId) => TimeSpan.FromMinutes(MinutesFor(accountId));

    /// <summary>A hand-edited settings file can hold any number; never wait past the longest choice or less than the shortest.</summary>
    internal static int Choice(int minutes) =>
        MinuteChoices.LastOrDefault(c => c <= minutes, MinuteChoices[0]);

    public async Task SetMinutesAsync(Guid accountId, int minutes)
    {
        var next = new Dictionary<string, int>(await settings.GetKeepActiveMinutesAsync().ConfigureAwait(false));
        if (Choice(minutes) == DefaultMinutes)
        {
            next.Remove(accountId.ToString("N"));
        }
        else
        {
            next[accountId.ToString("N")] = Choice(minutes);
        }

        await settings.SetKeepActiveMinutesAsync(next).ConfigureAwait(false);
        _minutes = next;
    }

    public void Start() => _timer ??= time.CreateTimer(_ => _ = TickAsync(), null, Every, Every);

    public async Task RefreshAsync()
    {
        IsOn = await settings.GetKeepActiveAsync().ConfigureAwait(false);
        _chosen = await settings.GetKeepActiveAccountsAsync().ConfigureAwait(false);
        _minutes = await settings.GetKeepActiveMinutesAsync().ConfigureAwait(false);
    }

    public async Task SetChosenAsync(Guid accountId, bool chosen)
    {
        var next = (await settings.GetKeepActiveAccountsAsync().ConfigureAwait(false)).ToHashSet();
        _ = chosen ? next.Add(accountId.ToString("N")) : next.Remove(accountId.ToString("N"));
        await settings.SetKeepActiveAccountsAsync(next).ConfigureAwait(false);
        _chosen = next;
    }

    internal async Task TickAsync()
    {
        if (_disposed || !_busy.Wait(0))
        {
            return;
        }

        try
        {
            await RefreshAsync().ConfigureAwait(false);
            if (!IsOn || NextDue() is not { } account || desktop.IsPersonBusy())
            {
                return;
            }

            await TapOneAsync(account).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Keep-active's check failed; it runs again shortly.");
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>
    /// The chosen account that has been idle the longest, if any has reached its limit and no other
    /// account's countdown ended less than <see cref="Gap"/> ago.
    /// </summary>
    private KeepActiveAccount? NextDue()
    {
        var now = time.GetUtcNow();
        if (now < _quietUntil)
        {
            return null;
        }

        var idle = activity.GetSnapshot().ToDictionary(a => a.AccountId, a => a.SinceActivity);
        return accounts()
            .Where(a => a.Ready && IsChosen(a.Id) && tracker.Attached.ContainsKey(a.Id))
            .Where(a => idle.GetValueOrDefault(a.Id) >= IdleLimitFor(a.Id))
            .Where(a => !_notBefore.TryGetValue(a.Id, out var when) || now >= when)
            .MaxBy(a => idle[a.Id]);
    }

    private async Task TapOneAsync(KeepActiveAccount account)
    {
        try
        {
            await CountDownAndTapAsync(account).ConfigureAwait(false);
        }
        finally
        {
            // Skipped, tapped or called off: the next account waits, so two windows never jump forward back to back.
            _quietUntil = time.GetUtcNow() + Gap;
        }
    }

    private async Task CountDownAndTapAsync(KeepActiveAccount account)
    {
        _notBefore[account.Id] = time.GetUtcNow() + TryAgainAfter;
        if (await notice.CountDownAsync(account.Name, CountdownSeconds).ConfigureAwait(false))
        {
            log.LogInformation("Keep-active {AccountId}: skipped with F8.", account.Id);
            return;
        }

        // Three seconds have passed: the person may have started typing, switched it off, or played there.
        await RefreshAsync().ConfigureAwait(false);
        var idle = activity.GetSnapshot().FirstOrDefault(a => a.AccountId == account.Id).SinceActivity;
        var stillReady = accounts().Any(a => a.Id == account.Id && a.Ready);
        if (_disposed || !IsOn || !IsChosen(account.Id) || !stillReady || idle < IdleLimitFor(account.Id)
            || desktop.IsPersonBusy() || !tracker.Attached.TryGetValue(account.Id, out var client))
        {
            return;
        }

        var result = desktop.Tap(client.Pid);
        log.LogInformation("Keep-active {AccountId}: {Result}.", account.Id, result);
        if (result == TapResult.Tapped)
        {
            var now = time.GetUtcNow();
            activity.MarkActive(account.Id, now);
            _notBefore.Remove(account.Id);
            KeptActive?.Invoke(account.Id, now);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer?.Dispose();
    }
}
