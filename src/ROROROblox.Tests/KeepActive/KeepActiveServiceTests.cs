using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ROROROblox.App.ViewModels;
using ROROROblox.App.KeepActive;
using ROROROblox.Core;
using ROROROblox.Core.Diagnostics;

namespace ROROROblox.Tests.KeepActive;

public class KeepActiveServiceTests
{
    private const int Pid = 4242;

    [Fact]
    public async Task AnAccountIdleForFifteenMinutes_GetsOneTap_AndCountsAsActive()
    {
        using var rig = await Rig.NewAsync();
        rig.Activity.Idle = TimeSpan.FromMinutes(14);
        await rig.Service.TickAsync();
        Assert.Empty(rig.Desktop.Taps);

        rig.Activity.Idle = TimeSpan.FromMinutes(15);
        await rig.Service.TickAsync();
        Assert.Equal([Pid], rig.Desktop.Taps);
        Assert.Equal(1, rig.Activity.Marked);
    }

    [Fact]
    public async Task OffByDefault_AndOffPerAccount()
    {
        using var rig = await Rig.NewAsync(on: false);
        await rig.Service.TickAsync();

        await rig.Settings.SetKeepActiveAsync(true);
        await rig.Service.SetChosenAsync(rig.Id, false);
        await rig.Service.TickAsync();

        Assert.Empty(rig.Desktop.Taps);
        Assert.Equal(0, rig.Notice.Shown);
    }

    [Fact]
    public async Task WhileThePersonIsBusy_NothingIsShownOrPressed()
    {
        using var rig = await Rig.NewAsync();
        rig.Desktop.Busy = true;
        await rig.Service.TickAsync();
        Assert.Equal(0, rig.Notice.Shown);
        Assert.Empty(rig.Desktop.Taps);
    }

    [Fact]
    public async Task StartingToTypeDuringTheCountdown_CallsItOff()
    {
        using var rig = await Rig.NewAsync();
        rig.Notice.During = () => rig.Desktop.Busy = true;
        await rig.Service.TickAsync();
        Assert.Equal(1, rig.Notice.Shown);
        Assert.Empty(rig.Desktop.Taps);
    }

    [Fact]
    public async Task SwitchingItOffDuringTheCountdown_CallsItOff()
    {
        using var rig = await Rig.NewAsync();
        rig.Notice.During = () => rig.Settings.SetKeepActiveAsync(false).GetAwaiter().GetResult();
        await rig.Service.TickAsync();
        Assert.Empty(rig.Desktop.Taps);
    }

    [Fact]
    public async Task F8_SkipsIt_AndItIsNotAskedAgainAtOnce()
    {
        using var rig = await Rig.NewAsync();
        rig.Notice.Skip = true;
        await rig.Service.TickAsync();
        await rig.Service.TickAsync();
        Assert.Equal(1, rig.Notice.Shown);
        Assert.Empty(rig.Desktop.Taps);
    }

    [Fact]
    public async Task WhenTheWindowDidNotComeToTheFront_TheAccountStaysDue()
    {
        using var rig = await Rig.NewAsync();
        rig.Desktop.Result = TapResult.WrongWindow;
        await rig.Service.TickAsync();
        Assert.Equal(0, rig.Activity.Marked);
        await rig.Service.TickAsync(); // not again within the minute
        Assert.Single(rig.Desktop.Taps);
    }

    [Fact]
    public async Task ADisconnectedOrClosedAccount_IsLeftAlone()
    {
        using var rig = await Rig.NewAsync();
        rig.Ready = false;
        await rig.Service.TickAsync();

        rig.Ready = true;
        rig.Tracker.AttachedMap.Clear();
        await rig.Service.TickAsync();
        Assert.Empty(rig.Desktop.Taps);
    }

    [Fact]
    public async Task TwoAccountsDueTogether_AreDoneAGapApart_NotBackToBack()
    {
        using var rig = await Rig.NewAsync();
        var second = await rig.AddAccountAsync(Pid + 1);
        rig.Activity.IdleOf[rig.Id] = TimeSpan.FromMinutes(17);
        rig.Activity.IdleOf[second] = TimeSpan.FromMinutes(16);

        await rig.Service.TickAsync();
        Assert.Equal([Pid], rig.Desktop.Taps); // the one closest to Roblox's 20 minutes goes first

        await rig.Service.TickAsync();
        rig.Clock.Advance(KeepActiveService.Gap - TimeSpan.FromSeconds(1));
        await rig.Service.TickAsync();
        Assert.Equal([Pid], rig.Desktop.Taps);
        Assert.Equal(1, rig.Notice.Shown);

        rig.Clock.Advance(TimeSpan.FromSeconds(1));
        await rig.Service.TickAsync();
        Assert.Equal([Pid, Pid + 1], rig.Desktop.Taps);
    }

    [Fact]
    public async Task ASkip_AlsoMakesTheNextAccountWait()
    {
        using var rig = await Rig.NewAsync();
        await rig.AddAccountAsync(Pid + 1);
        rig.Notice.Skip = true;
        await rig.Service.TickAsync();
        await rig.Service.TickAsync();
        Assert.Equal(1, rig.Notice.Shown);
    }

    [Fact]
    public async Task AnAccountsOwnIdleTime_IsUsedInsteadOfFifteenMinutes()
    {
        using var rig = await Rig.NewAsync();
        await rig.Service.SetMinutesAsync(rig.Id, 5);
        Assert.Equal(5, rig.Service.MinutesFor(rig.Id));

        rig.Activity.Idle = TimeSpan.FromMinutes(4);
        await rig.Service.TickAsync();
        Assert.Empty(rig.Desktop.Taps);

        rig.Activity.Idle = TimeSpan.FromMinutes(5);
        await rig.Service.TickAsync();
        Assert.Equal([Pid], rig.Desktop.Taps);
    }

    [Fact]
    public async Task ALongerIdleTime_WaitsLonger()
    {
        using var rig = await Rig.NewAsync();
        await rig.Service.SetMinutesAsync(rig.Id, 17);
        rig.Activity.Idle = TimeSpan.FromMinutes(16);
        await rig.Service.TickAsync();
        Assert.Empty(rig.Desktop.Taps);
        Assert.Equal(0, rig.Notice.Shown);
    }

    [Fact]
    public async Task TheIdleTime_IsRemembered_AndFifteenIsNotWrittenDown()
    {
        using var rig = await Rig.NewAsync();
        await rig.Service.SetMinutesAsync(rig.Id, 10);
        Assert.Equal(10, (await rig.Settings.GetKeepActiveMinutesAsync())[rig.Id.ToString("N")]);

        await rig.Service.SetMinutesAsync(rig.Id, 15);
        Assert.Empty(await rig.Settings.GetKeepActiveMinutesAsync());
        Assert.Equal(KeepActiveService.DefaultMinutes, rig.Service.MinutesFor(rig.Id));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(5, 5)]
    [InlineData(12, 10)]
    [InlineData(17, 17)]
    [InlineData(19, 17)] // a hand-edited file never waits past the longest choice
    public void AnyNumber_ReadsAsAChoice(int written, int read) => Assert.Equal(read, KeepActiveService.Choice(written));

    [Fact]
    public void TheLongestChoice_LeavesRoomBeforeRobloxsTwentyMinutes()
    {
        var worst = TimeSpan.FromMinutes(KeepActiveService.MinuteChoices.Max())
            + 2 * KeepActiveService.Gap + 3 * TimeSpan.FromSeconds(KeepActiveService.CountdownSeconds + 5);
        Assert.True(worst < TimeSpan.FromMinutes(20), worst.ToString());
    }

    [Fact]
    public async Task APress_IsReportedWithItsTime_ASkipIsNot()
    {
        using var rig = await Rig.NewAsync();
        var seen = new List<(Guid, DateTimeOffset)>();
        rig.Service.KeptActive += (id, at) => seen.Add((id, at));

        rig.Notice.Skip = true;
        await rig.Service.TickAsync();
        Assert.Empty(seen);

        rig.Notice.Skip = false;
        rig.Clock.Advance(KeepActiveService.TryAgainAfter);
        await rig.Service.TickAsync();
        Assert.Equal([(rig.Id, rig.Clock.GetUtcNow())], seen);
    }

    [Fact]
    public async Task APressThatDidNotLand_IsNotReported()
    {
        using var rig = await Rig.NewAsync();
        var seen = 0;
        rig.Service.KeptActive += (_, _) => seen++;
        rig.Desktop.Result = TapResult.WrongWindow;
        await rig.Service.TickAsync();
        Assert.Equal(0, seen);
    }

    [Fact]
    public void TheRow_ShowsWhenItWasLastKeptActive()
    {
        var row = new AccountSummary(new Account(Guid.NewGuid(), "TestAlt", "https://example.com/a.png", DateTimeOffset.UtcNow, null) { RobloxUserId = 1L });
        Assert.False(row.ShowKeptActiveBadge);
        Assert.Equal(string.Empty, row.KeptActiveText);

        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        row.LastKeptActiveAt = new DateTimeOffset(2026, 12, 20, 14, 5, 0, TimeSpan.Zero);

        Assert.True(row.ShowKeptActiveBadge);
        Assert.True(row.HasFactsLine);
        Assert.Contains(ROROROblox.App.Localization.DisplayDate.TimeOfDay(row.LastKeptActiveAt.Value), row.KeptActiveText);
        Assert.Contains(nameof(AccountSummary.HasFactsLine), changed);
        Assert.Contains(nameof(AccountSummary.KeptActiveText), changed);
    }

    [Fact]
    public void WindowsAcceptsTheKeyPressStructure() => Assert.Equal(40, Win32KeepActiveDesktop.InputSize);

    [Fact]
    public void OnlyOneFileInTheAppCanPressAKey()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "ROROROblox.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        var separator = Path.DirectorySeparatorChar;
        var files = new[] { "ROROROblox.App", "ROROROblox.Core" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{separator}obj{separator}") && !f.Contains($"{separator}bin{separator}"))
            .Where(f => File.ReadAllText(f) is var code
                && (code.Contains("SendInput(") || code.Contains("keybd_event") || code.Contains("WM_KEYDOWN") || code.Contains("SendKeys")))
            .Select(Path.GetFileName);
        Assert.Equal(["Win32KeepActiveDesktop.cs"], files);
    }

    private sealed class Rig : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"altdeck-keep-{Guid.NewGuid():N}.json");

        private readonly List<Guid> _others = [];

        private Rig()
        {
            Settings = new AppSettings(_path);
            Service = new KeepActiveService(Settings, Activity, Tracker, Desktop, Notice,
                () => [new KeepActiveAccount(Id, "Alt", Ready), .. _others.Select(o => new KeepActiveAccount(o, "Alt2", true))],
                Clock, NullLogger.Instance);
        }

        public Guid Id { get; } = Guid.NewGuid();
        public bool Ready { get; set; } = true;
        public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        public AppSettings Settings { get; }
        public FakeActivity Activity { get; } = new();
        public MainViewModelTests.FakeRobloxProcessTracker Tracker { get; } = new();
        public FakeDesktop Desktop { get; } = new();
        public FakeNotice Notice { get; } = new();
        public KeepActiveService Service { get; }

        public static async Task<Rig> NewAsync(bool on = true)
        {
            var rig = new Rig();
            rig.Activity.Id = rig.Id;
            rig.Tracker.AttachedMap[rig.Id] = new TrackedProcess(Pid, DateTimeOffset.UtcNow);
            if (on)
            {
                await rig.Settings.SetKeepActiveAsync(true);
            }

            await rig.Service.SetChosenAsync(rig.Id, true);
            return rig;
        }

        /// <summary>A second chosen, running account, idle as long as the first.</summary>
        public async Task<Guid> AddAccountAsync(int pid)
        {
            var id = Guid.NewGuid();
            _others.Add(id);
            Activity.IdleOf[id] = Activity.IdleOf[Id];
            Tracker.AttachedMap[id] = new TrackedProcess(pid, DateTimeOffset.UtcNow);
            await Service.SetChosenAsync(id, true);
            return id;
        }

        public void Dispose()
        {
            Service.Dispose();
            Settings.Dispose();
            File.Delete(_path);
        }
    }

    private sealed class FakeDesktop : IKeepActiveDesktop
    {
        public bool Busy { get; set; }
        public TapResult Result { get; set; } = TapResult.Tapped;
        public List<int> Taps { get; } = [];

        public bool IsPersonBusy() => Busy;

        public TapResult Tap(int pid)
        {
            Taps.Add(pid);
            return Result;
        }
    }

    private sealed class FakeNotice : IKeepActiveNotice
    {
        public bool Skip { get; set; }
        public Action? During { get; set; }
        public int Shown { get; private set; }

        public Task<bool> CountDownAsync(string accountName, int seconds)
        {
            Shown++;
            During?.Invoke();
            return Task.FromResult(Skip);
        }
    }

    private sealed class FakeActivity : IActivityMonitor
    {
        private Guid _id;

        public Guid Id
        {
            get => _id;
            set
            {
                _id = value;
                IdleOf[value] = TimeSpan.FromMinutes(16);
            }
        }

        public Dictionary<Guid, TimeSpan> IdleOf { get; } = [];

        /// <summary>Sets every account's idle time.</summary>
        public TimeSpan Idle
        {
            set
            {
                foreach (var id in IdleOf.Keys.ToList())
                {
                    IdleOf[id] = value;
                }
            }
        }

        public int Marked { get; private set; }
        public TimeSpan WarnThreshold { get; set; }

        public event EventHandler<IReadOnlyList<Guid>>? WarnThresholdCrossed { add { } remove { } }

        public void OnAccountLaunched(Guid accountId) { }
        public void OnAccountExited(Guid accountId) { }
        public void Start() { }
        public void Stop() { }
        public void Sample() { }
        public void MarkActive(Guid accountId, DateTimeOffset nowUtc)
        {
            Marked++;
            IdleOf[accountId] = TimeSpan.Zero;
        }
        public IReadOnlyList<AccountActivity> GetSnapshot() => [.. IdleOf.Select(kv => new AccountActivity(kv.Key, default, kv.Value))];
    }
}
