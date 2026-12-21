using ROROROblox.Core;
using ROROROblox.Core.Diagnostics;

namespace ROROROblox.Tests.Rejoin;

/// <summary>AltDeck's additions to auto rejoin: acting on Roblox's own disconnect line, and never against the person.</summary>
public class LogDropRejoinTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 13, 0, 0, TimeSpan.Zero);

    // Lines as Roblox wrote them on this PC on 2026-12-20. Ids and addresses replaced.
    private const string Teleport = "2026-12-20T13:26:59.306Z,59.306477,79f0,6,Info [DFLog::NetworkClient] Client:Disconnect";
    private const string OtherDevice = "2026-12-20T13:33:32.404Z,452.404572,706c,7 [FLog::Network] Client has been disconnected with reason: Disconnected from game, possibly due to game joined from another device";

    private static AutoRejoinCandidate Row(bool inGame = true, double? droppedAt = null, bool elsewhere = false) => new(
        Id, Enabled: true, IsMain: false, IsRunning: true, inGame, CurrentServer: null, StopInProgress: false,
        LogDropAt: droppedAt is { } s ? T0.AddSeconds(s) : null, PlayingElsewhere: elsewhere);

    private static IReadOnlyList<AutoRejoinAction> At(AutoRejoinMonitor m, double seconds, AutoRejoinCandidate row) =>
        m.Tick(T0.AddSeconds(seconds), [row]);

    [Fact]
    public void ADisconnectInTheLog_IsRejoinedAfterTwentySeconds_EvenWhilePresenceLags()
    {
        var m = new AutoRejoinMonitor();
        m.NotifyLaunched(Id, T0);
        At(m, 60, Row());
        Assert.Empty(At(m, 119, Row(droppedAt: 100)));
        var rejoin = Assert.IsType<AutoRejoinAction.Rejoin>(Assert.Single(At(m, 120, Row(droppedAt: 100))));
        Assert.False(rejoin.FailedJoin);
    }

    [Fact]
    public void AClientThatReconnected_IsLeftAlone()
    {
        var m = new AutoRejoinMonitor();
        At(m, 60, Row());
        Assert.Empty(At(m, 110, Row(droppedAt: 100)));
        Assert.Empty(At(m, 130, Row())); // the join cleared the state
    }

    [Fact]
    public void ADisconnectFromBeforeTheLaunch_IsNotActedOnAgain()
    {
        var m = new AutoRejoinMonitor();
        At(m, 60, Row());
        Assert.Single(At(m, 120, Row(droppedAt: 100)));
        m.NotifyLaunched(Id, T0.AddSeconds(125));
        Assert.Empty(At(m, 130, Row(inGame: false, droppedAt: 100)));
    }

    [Fact]
    public void AtMostThreeRejoinsAnHour_ThenItPauses()
    {
        var m = new AutoRejoinMonitor();
        for (var i = 0; i < 3; i++)
        {
            Assert.IsType<AutoRejoinAction.Rejoin>(Assert.Single(At(m, (i * 100) + 50, Row(droppedAt: (i * 100) + 10))));
            m.NotifyLaunched(Id, T0.AddSeconds((i * 100) + 55));
        }

        Assert.IsType<AutoRejoinAction.Pause>(Assert.Single(At(m, 400, Row(droppedAt: 360))));
    }

    [Fact]
    public void PlayingOnThePhone_IsNeverInterrupted_NotEvenAfterwards()
    {
        var m = new AutoRejoinMonitor();
        At(m, 0, Row());
        Assert.Empty(At(m, 60, Row(inGame: true, elsewhere: true)));    // on the phone
        Assert.Empty(At(m, 7200, Row(inGame: false, elsewhere: true))); // and done there
    }

    [Fact]
    public void MovingBetweenAreas_WritesNoDisconnect() => Assert.Null(ClientLogSignals.Parse(Teleport));

    [Fact]
    public void JoiningOnAnotherDevice_IsRecognised_AndOnlyAJoinClearsIt()
    {
        var signal = ClientLogSignals.Parse(OtherDevice);
        Assert.Equal(ClientLogSignalKind.PlayingElsewhere, signal!.Kind);

        var fold = new LandingFold();
        fold.Apply(signal);
        fold.Apply(new ClientLogSignal(ClientLogSignalKind.Dropped, signal.AtUtc) { Code = 273 });
        fold.Apply(new ClientLogSignal(ClientLogSignalKind.ConnectionLost, signal.AtUtc));
        Assert.Equal(LandingKind.PlayingElsewhere, fold.State.Kind);

        fold.Apply(new ClientLogSignal(ClientLogSignalKind.Joined, signal.AtUtc.AddMinutes(5)));
        Assert.Equal(LandingKind.None, fold.State.Kind);
    }

    [Fact]
    public async Task HomeServersAndTheMainSwitch_AreRemembered()
    {
        var path = Path.Combine(Path.GetTempPath(), $"altdeck-home-{Guid.NewGuid():N}.json");
        try
        {
            using (var first = new AppSettings(path))
            {
                Assert.False(await first.GetRejoinMainAsync());
                Assert.Empty(await first.GetHomeServersAsync());
                await first.SetHomeServersAsync(new Dictionary<string, string> { ["a"] = "b" });
                await first.SetRejoinMainAsync(true);
            }

            using var second = new AppSettings(path);
            Assert.Equal("b", (await second.GetHomeServersAsync())["a"]);
            Assert.True(await second.GetRejoinMainAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
