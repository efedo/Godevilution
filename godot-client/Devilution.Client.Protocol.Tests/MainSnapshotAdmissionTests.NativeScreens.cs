using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class MainSnapshotAdmissionTests
{
    [Fact]
    public async Task SkippingEndingCreditsClosesTheOwnedHostAndReleasesTheActualRosterLease()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false);
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        scene.ObserveNativeFrame();

        var root = Directory.CreateTempSubdirectory("credits-roster-");
        try {
            var roster = new LocalHeroRoster(root.FullName);
            var hero = roster.Create("Warrior", 0, GameMode.SinglePlayer);
            using var lease = roster.Lease(hero);
            var host = new EndingOwnedHost();
            scene.AttachRosterOwnership(host, hero, lease);
            Assert.Throws<IOException>(() => roster.Delete(hero));

            var victory = scene.AdmissionModel.Snapshot!.Clone();
            victory.Tick++;
            victory.VictoryTriggered = true;
            Assert.True(scene.PumpAdmissionScene([new(Snapshot: victory)]));
            scene.ObserveNativeFrame();
            var ready = victory.Clone();
            ready.Tick += 140;
            Assert.True(scene.PumpAdmissionScene([new(Snapshot: ready)]));
            scene.ObserveNativeFrame();
            Assert.Equal(NativeMovie.Loopdend, screens.Program[^1].Id);
            Assert.True(scene.LegacyVictoryHidden);

            screens.CompleteMovie();
            scene.ObserveNativeFrame();
            var exit = Assert.IsAssignableFrom<Task>(scene.ScreenMenuExit);
            await host.Closing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.False(exit.IsCompleted);
            Assert.Throws<IOException>(() => roster.Delete(hero));
            host.Finish();
            await exit;
            Assert.False(client.IsConnected);
            Assert.False(scene.HasOwnedHero);
            Assert.True(scene.AdmissionMenuVisible);
            roster.Delete(hero);
            Assert.Empty(roster.List(GameMode.SinglePlayer));
        } finally {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RestoredVictoryRetainsTheLegacyBannerThroughLaterSnapshots()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false, snapshotFactory: tick => {
            var snapshot = FullSnapshot(tick);
            snapshot.VictoryTriggered = true;
            return snapshot;
        });
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        scene.ObserveNativeFrame();
        var later = scene.AdmissionModel.Snapshot!.Clone();
        later.Tick += 160;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: later)]));
        scene.ObserveNativeFrame();
        Assert.Empty(screens.Program);
        Assert.False(scene.LegacyVictoryHidden);
        Assert.Null(scene.ScreenMenuExit);
    }

    [Fact]
    public async Task EscapeAndBothRestartButtonsWaitForTheSameDeathBoundaryAsThePrompt()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false);
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        scene.ObserveNativeFrame();

        var death = scene.AdmissionModel.Snapshot!.Clone();
        death.Tick++;
        death.Players[0].Life = 0;
        death.Players[0].CombatMode = PlayerCombatMode.Death;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: death)]));
        scene.ObserveNativeFrame();
        Assert.True(scene.LegacyRestartHidden);
        Assert.False(screens.RestartReady);
        Assert.False(scene.AttemptDeathEscape());
        Assert.False(scene.AttemptLegacyRestart());
        screens.RestartPressed();
        Assert.Null(scene.RestartConfirmation);
        Assert.Null(scene.ScreenCommand);

        var ready = death.Clone();
        ready.Tick += 30;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: ready)]));
        scene.ObserveNativeFrame();
        Assert.True(screens.RestartReady);
        Assert.True(scene.AttemptDeathEscape());
        await scene.RestartConfirmation!();
        Assert.NotNull(scene.ScreenCommand?.RestartTownRequested);
        Assert.True(scene.AttemptLegacyRestart());
    }

    [Theory]
    [InlineData(ClientSplash.None, false, false)]
    [InlineData(ClientSplash.Title, false, true)]
    [InlineData(ClientSplash.LogoAndTitle, true, true)]
    public async Task IntroOffStillShowsTheSelectedTitleAfterTheOptionalLogo(ClientSplash splash, bool logo, bool title)
    {
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens(new() { Intro = ClientIntro.Off, Splash = splash });
        var startup = new NativeMenuStartup();
        startup.Start(scene.PlayIntro);
        Assert.Equal(logo, screens.Program.Any(step => step.Id == NativeMovie.Logo));
        Assert.DoesNotContain(screens.Program, step => step.Id == NativeMovie.Diablo1);
        if (logo) {
            Assert.False(startup.TakeTitle(scene.ShowNativeTitleSplash, () => true));
            screens.CompleteMovie();
        }
        Assert.Equal(title, startup.TakeTitle(scene.ShowNativeTitleSplash, () => true));
        Assert.False(startup.TakeTitle(scene.ShowNativeTitleSplash, () => true));
    }

    private sealed class EndingOwnedHost : IAsyncDisposable
    {
        private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Closing => closing.Task;
        public ValueTask DisposeAsync()
        {
            closing.SetResult();
            return new(closed.Task);
        }
        public void Finish() => closed.SetResult();
    }
}
