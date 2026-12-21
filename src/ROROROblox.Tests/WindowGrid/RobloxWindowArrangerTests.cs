using ROROROblox.App.WindowGrid;
using ROROROblox.Core;
using ROROROblox.Core.WindowGrid;

namespace ROROROblox.Tests.WindowGrid;

public class RobloxWindowArrangerTests
{
    private static readonly GridRect Screen = new(0, 0, 1920, 1032);

    /// <summary>Windows that refuse to go under a minimum, as Roblox's do. Handle = pid + 1000.</summary>
    private sealed class FakeWindows(int minWidth = 816, int minHeight = 638) : IRobloxWindows
    {
        public Dictionary<nint, GridRect> Open { get; } = [];
        public HashSet<nint> FullScreen { get; } = [];
        public List<nint> Order { get; } = [];

        public FakeWindows With(params int[] pids)
        {
            foreach (var pid in pids) Open[pid + 1000] = new GridRect(pid, pid, 900, 700);
            return this;
        }

        public nint Find(int pid) => Open.ContainsKey(pid + 1000) ? pid + 1000 : 0;
        public bool IsFullScreen(nint window) => FullScreen.Contains(window);
        public WindowState? Read(nint window) => new(Open[window], false, false);
        public GridRect WorkArea(nint window) => Screen;
        public GridRect? VisibleBounds(nint window) => Open[window];
        public void Restore(nint window, WindowState state) => Open[window] = state.Normal;

        public void Place(nint window, GridRect r)
        {
            Order.Add(window);
            Open[window] = r with { Width = Math.Max(r.Width, minWidth), Height = Math.Max(r.Height, minHeight) };
        }
    }

    private static RobloxWindowArranger Arranger(IRobloxWindows windows) => new(windows, _ => Task.CompletedTask);

    [Fact]
    public async Task TwoWindows_SplitTheScreen()
    {
        var windows = new FakeWindows().With(1, 2);
        var result = await Arranger(windows).ArrangeAsync(GridMode.SideBySide, [1, 2]);

        Assert.Equal(new ArrangeResult(2, 0), result);
        Assert.Equal(new GridRect(0, 0, 960, 1032), windows.Open[1001]);
        Assert.Equal(new GridRect(960, 0, 960, 1032), windows.Open[1002]);
    }

    [Fact]
    public async Task WhenTheyDoNotFit_TheRealMinimumIsMeasured_AndEveryWindowStaysOnScreen()
    {
        var windows = new FakeWindows().With(1, 2, 3);
        await Arranger(windows).ArrangeAsync(GridMode.SideBySide, [1, 2, 3]);

        Assert.All(windows.Open.Values, r => Assert.True(r.Right <= Screen.Right, $"{r} runs off the screen"));
        Assert.Equal(3, windows.Open.Values.Select(r => r.X).Distinct().Count());
    }

    [Fact]
    public async Task FullScreenWindows_AreLeftAlone()
    {
        var windows = new FakeWindows().With(1, 2);
        windows.FullScreen.Add(1001);

        Assert.Equal(new ArrangeResult(1, 1), await Arranger(windows).ArrangeAsync(GridMode.Grid, [1, 2]));
        Assert.DoesNotContain((nint)1001, windows.Order);
    }

    [Fact]
    public async Task PutBack_AfterTwoArranges_ReturnsToTheUsersOwnPlace()
    {
        var windows = new FakeWindows().With(1, 2);
        var before = windows.Open.ToDictionary();
        var arranger = Arranger(windows);

        await arranger.ArrangeAsync(GridMode.SideBySide, [1, 2]);
        await arranger.ArrangeAsync(GridMode.MainPlusSmall, [1, 2]);

        Assert.Equal(2, await arranger.PutBackAsync());
        Assert.Equal(before, windows.Open);
        Assert.Equal(0, await arranger.PutBackAsync());
    }

    [Fact]
    public async Task PutBack_SkipsAWindowThatClosed()
    {
        var windows = new FakeWindows().With(1, 2);
        var arranger = Arranger(windows);
        await arranger.ArrangeAsync(GridMode.SideBySide, [1, 2]);
        windows.Open.Remove(1002);

        Assert.Equal(1, await arranger.PutBackAsync());
    }

    [Fact]
    public async Task NothingOpen_DoesNothing() =>
        Assert.Equal(default, await Arranger(new FakeWindows()).ArrangeAsync(GridMode.Grid, [1, 2]));

    [Fact]
    public async Task TheSettings_DefaultOff_AndAreRemembered()
    {
        var path = Path.Combine(Path.GetTempPath(), $"altdeck-grid-{Guid.NewGuid():N}.json");
        try
        {
            using (var first = new AppSettings(path))
            {
                Assert.Equal(GridMode.SideBySide, await first.GetWindowGridModeAsync());
                Assert.False(await first.GetArrangeAfterLaunchAsync());
                await first.SetWindowGridModeAsync(GridMode.MainPlusSmall);
                await first.SetArrangeAfterLaunchAsync(true);
            }

            using var second = new AppSettings(path);
            Assert.Equal(GridMode.MainPlusSmall, await second.GetWindowGridModeAsync());
            Assert.True(await second.GetArrangeAfterLaunchAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
