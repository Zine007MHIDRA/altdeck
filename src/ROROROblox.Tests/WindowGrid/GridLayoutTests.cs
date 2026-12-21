using ROROROblox.Core.WindowGrid;

namespace ROROROblox.Tests.WindowGrid;

public class GridLayoutTests
{
    private const int MinW = 816;
    private const int MinH = 638;

    public static TheoryData<GridMode, int, int, int, int, int> Everything()
    {
        var data = new TheoryData<GridMode, int, int, int, int, int>();
        foreach (var mode in Enum.GetValues<GridMode>())
        foreach (var count in new[] { 1, 2, 3, 4, 6 })
        foreach (var (x, y, w, h) in new[] { (0, 0, 1920, 1032), (0, 0, 1366, 720), (0, 0, 1536, 816), (0, 0, 2560, 1392), (-1920, 40, 1920, 1000) })
            data.Add(mode, count, x, y, w, h);
        return data;
    }

    [Theory]
    [MemberData(nameof(Everything))]
    public void EveryWindowKeepsRobloxsMinimumAndItsTitleStartsOnScreen(GridMode mode, int count, int x, int y, int w, int h)
    {
        var area = new GridRect(x, y, w, h);
        var rects = GridLayout.Arrange(mode, count, area, MinW, MinH);

        Assert.Equal(count, rects.Count);
        Assert.All(rects, r =>
        {
            Assert.True(r.Width >= MinW && r.Height >= MinH, $"{r} is below the minimum");
            Assert.InRange(r.X, area.X, area.Right - GridLayout.MinStepX);
            Assert.InRange(r.Y, area.Y, area.Bottom - GridLayout.MinStepY);
        });
        Assert.Equal(count, rects.Select(r => (r.X, r.Y)).Distinct().Count());
    }

    [Fact]
    public void TwoSideBySide_FillTheScreenWithoutOverlap()
    {
        var rects = GridLayout.Arrange(GridMode.SideBySide, 2, new GridRect(0, 0, 1920, 1032), MinW, MinH);
        Assert.Equal([new GridRect(0, 0, 960, 1032), new GridRect(960, 0, 960, 1032)], rects);
    }

    [Fact]
    public void OddWidths_LeaveNoGap()
    {
        var rects = GridLayout.Arrange(GridMode.SideBySide, 3, new GridRect(0, 0, 2563, 1400), MinW, MinH);
        Assert.Equal(rects[0].Right, rects[1].X);
        Assert.Equal(rects[1].Right, rects[2].X);
        Assert.Equal(2563, rects[2].Right);
    }

    [Fact]
    public void ThreeInAGrid_LastOneTakesItsWholeRow()
    {
        var rects = GridLayout.Arrange(GridMode.Grid, 3, new GridRect(0, 0, 2560, 1392), MinW, MinH);
        Assert.Equal(2560, rects[2].Width);
        Assert.Equal(rects[0].Bottom, rects[2].Y);
    }

    [Fact]
    public void ThreeThatDoNotFit_OverlapInsideTheScreen()
    {
        var area = new GridRect(0, 0, 1920, 1032);
        var rects = GridLayout.Arrange(GridMode.SideBySide, 3, area, MinW, MinH);
        Assert.Equal(area.Right, rects[2].Right);
        Assert.True(rects[1].X - rects[0].X >= GridLayout.MinStepX);
    }

    [Fact]
    public void MainPlusSmall_MainIsFirstAndWidest()
    {
        var rects = GridLayout.Arrange(GridMode.MainPlusSmall, 3, new GridRect(0, 0, 2560, 1392), MinW, MinH);
        Assert.Equal((0, 0), (rects[0].X, rects[0].Y));
        Assert.All(rects.Skip(1), r => Assert.True(r.Width < rects[0].Width));
    }

    [Theory]
    [InlineData(0, 1920, 1032)]
    [InlineData(2, 0, 0)]
    public void NothingToArrange_IsEmpty(int count, int w, int h) =>
        Assert.Empty(GridLayout.Arrange(GridMode.Grid, count, new GridRect(0, 0, w, h), MinW, MinH));
}
