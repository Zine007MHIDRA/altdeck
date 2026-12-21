using ROROROblox.Core;
using ROROROblox.Core.LowMemory;

namespace ROROROblox.Tests.LowMemory;

public class LowMemoryRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    // mode, main, account's cap, in the file, remembered, expected
    [InlineData(true, false, null, 144, 144, 20)]   // an alt gets the low cap
    [InlineData(true, false, 60, 144, 144, 20)]     // even with a higher one of its own
    [InlineData(true, false, 15, 144, 144, 15)]     // a lower one of its own stays
    [InlineData(true, true, 120, 20, 144, 120)]     // the main's own cap always wins
    [InlineData(true, true, null, 20, 144, 144)]    // an alt's cap left in the file never reaches the main
    [InlineData(true, true, null, 20, null, 60)]    // nothing remembered: Roblox's usual 60
    [InlineData(true, true, null, 144, 144, null)]  // the person's own value is in the file: leave it alone
    [InlineData(true, true, null, -1, null, null)]  // Roblox's "default"
    [InlineData(true, true, null, null, null, null)]
    [InlineData(false, false, null, 20, 144, 144)]  // mode off: alts recover as well
    [InlineData(false, false, 30, 20, 144, 30)]
    public void FpsCap(bool mode, bool main, int? own, int? inFile, int? remembered, int? expected) =>
        Assert.Equal(expected, LowMemoryRules.FpsCap(mode, 20, main, own, inFile, remembered));

    private static RestartCandidate Alt => new(Guid.NewGuid(), OverCap: true, IsMain: false, IsForeground: false,
        Blocked: false, SinceUsed: TimeSpan.FromMinutes(30), LastRestart: null);

    [Fact]
    public void AnUnusedAltOverTheCap_IsRestarted() => Assert.True(LowMemoryRules.ShouldRestart(Alt, Now));

    [Fact]
    public void NothingElseIsRestarted()
    {
        Assert.False(LowMemoryRules.ShouldRestart(Alt with { OverCap = false }, Now));
        Assert.False(LowMemoryRules.ShouldRestart(Alt with { IsMain = true }, Now));
        Assert.False(LowMemoryRules.ShouldRestart(Alt with { IsForeground = true }, Now));
        Assert.False(LowMemoryRules.ShouldRestart(Alt with { Blocked = true }, Now));
        Assert.False(LowMemoryRules.ShouldRestart(Alt with { SinceUsed = TimeSpan.FromMinutes(9) }, Now));
        Assert.False(LowMemoryRules.ShouldRestart(Alt with { LastRestart = Now.AddHours(-2.9) }, Now));
        Assert.True(LowMemoryRules.ShouldRestart(Alt with { LastRestart = Now.AddHours(-3) }, Now));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    public void OnlyAnAltInTheBackgroundGivesWay(bool mode, bool main, bool front, bool expected) =>
        Assert.Equal(expected, LowMemoryRules.RunsInBackground(mode, main, front));

    [Fact]
    public async Task TheCapInRobloxsFile_IsReadBack()
    {
        var root = Path.Combine(Path.GetTempPath(), $"altdeck-fps-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var writer = new GlobalBasicSettingsWriter(root);
            Assert.Null(await writer.ReadFramerateCapAsync());

            await File.WriteAllTextAsync(Path.Combine(root, "GlobalBasicSettings_13.xml"),
                "<roblox><Item><Properties><int name=\"FramerateCap\">144</int></Properties></Item></roblox>");
            Assert.Equal(144, await writer.ReadFramerateCapAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task TheSettings_AreOffByDefault_AndRemembered()
    {
        var path = Path.Combine(Path.GetTempPath(), $"altdeck-low-{Guid.NewGuid():N}.json");
        try
        {
            using (var first = new AppSettings(path))
            {
                Assert.False(await first.GetLowMemoryModeAsync());
                Assert.False(await first.GetAutoRestartAltsAsync());
                Assert.Equal(20, await first.GetLowMemoryAltFpsAsync());
                await first.SetLowMemoryModeAsync(true);
                await first.SetLowMemoryAltFpsAsync(3);
                await first.SetOwnFpsAsync(144);
            }

            using var second = new AppSettings(path);
            Assert.True(await second.GetLowMemoryModeAsync());
            Assert.Equal(10, await second.GetLowMemoryAltFpsAsync());
            Assert.Equal(144, await second.GetOwnFpsAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
