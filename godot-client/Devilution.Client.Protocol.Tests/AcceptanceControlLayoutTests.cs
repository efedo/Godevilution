using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;
using Bounds = Devilution.Client.Acceptance.AcceptanceControlLayout.Bounds;
using Observation = Devilution.Client.Acceptance.AcceptanceControlLayout.Observation;

namespace Devilution.Client.Protocol.Tests;

public sealed class AcceptanceControlLayoutTests
{
    [Fact]
    public async Task PortalArrivalWaitsForNativeNewLevelAndTheFollowingHudRefreshBeforeQuickUse()
    {
        // 28an: UsePortal 701 succeeded at 65333; the Town arrival had 9840 life.
        // Native NewLevel disables the belt. The same enabled button is usable after arrival/HUD admission.
        var scene = new Snapshot { Tick = 65333 };
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 0, Life = 9840, LifeMaximum = 15488, CombatMode = PlayerCombatMode.NewLevel };
        player.Belt.Add(new BeltItemSnapshot { Slot = 2, ItemSeed = 1338310702,
            State = new ItemStateSnapshot { StableItemId = 2181, ItemActionKind = ItemActionKind.RestoreFullLife } });
        scene.Players.Add(player);
        var boundary = new AcceptanceCommandBoundary.Observation(scene,
            new() { ClientSequence = 701, AppliedTick = 65333, Status = CommandStatus.Accepted }, 701, 0);
        var viewport = new Bounds(0, 0, 1280, 720); var frames = 0; var hudEnabled = false;
        await AcceptanceControlLayout.WaitAsync(() => {
            AcceptanceCommandBoundary.RequireAlive(boundary, "QuickUseBelt3");
            return new(true, new(20, 80, 28, 24), viewport, viewport, Enabled: hudEnabled);
        }, () => { }, () => {
            frames++; scene.Tick++;
            if (frames == 2) player.CombatMode = PlayerCombatMode.Stand;
            if (frames == 4) hudEnabled = AuthoritativeBeltConsumableSelector.Select(player, 2) is not null;
            return Task.CompletedTask;
        }, () => frames > 6, "QuickUseBelt3 after Town Portal");
        Assert.Equal(5, frames); Assert.True(hudEnabled);
        var item = AuthoritativeBeltConsumableSelector.Select(player, 2);
        Assert.Equal(2181U, item!.StableItemId); Assert.Equal(2U, item.Slot);
        Assert.Equal(701UL, boundary.LastQueuedSequence); // Waiting never substitutes a direct command for a real click.
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task DisabledHealingControlsRemainBoundedAndDeathFailsWhileWaiting(bool died)
    {
        var scene = new Snapshot { Tick = 65333, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 0, Life = 9840 } } };
        var boundary = new AcceptanceCommandBoundary.Observation(scene, null, 0, 0);
        var viewport = new Bounds(0, 0, 1280, 720); var frames = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => AcceptanceControlLayout.WaitAsync(() => {
            AcceptanceCommandBoundary.RequireAlive(boundary, "QuickUseBelt3");
            return new(true, new(20, 80, 28, 24), viewport, viewport, Enabled: false);
        }, () => { }, () => { if (++frames == 2 && died) scene.Players[0].Life = 0; return Task.CompletedTask; },
            () => frames >= 4, "QuickUseBelt3"));
        Assert.Contains("QuickUseBelt3", error.Message);
        Assert.Contains(died ? "character died" : "Enabled = False", error.Message);
        Assert.Equal(died ? 2 : 4, frames);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task TabSelectionWaitsForTheObservedPageUnderDelayedOrMisplacedInput(bool misplaced)
    {
        var page = 0; var frames = 0; var clicks = 0;
        await AcceptanceControlLayout.SelectPageAsync(() => page, 4, () => {
            if (++clicks == 1 && misplaced) page = 1; // The tab bar moved during the previous hover.
            return Task.CompletedTask;
        }, () => { if (++frames == 9) page = 4; return Task.CompletedTask; }, () => frames > 12, "Select Routes");
        Assert.Equal(4, page); Assert.InRange(frames, 10, 12); Assert.InRange(clicks, 1, 3);
    }

    [Fact]
    public async Task MissingTabInputHasThreeRealClickAttemptsAndAnActualPageDiagnostic()
    {
        var frames = 0; var clicks = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => AcceptanceControlLayout.SelectPageAsync(() => 1, 4,
            () => { clicks++; return Task.CompletedTask; }, () => { frames++; return Task.CompletedTask; },
            () => frames >= 6, "Select Routes"));
        Assert.Equal(3, clicks); Assert.Equal(6, frames);
        Assert.Contains("Select Routes", error.Message); Assert.Contains("current=1", error.Message);
    }

    [Fact]
    public async Task AnAlreadySelectedTabOnlyWaitsForItsStablePageAndDoesNotClickAgain()
    {
        var frames = 0;
        await AcceptanceControlLayout.SelectPageAsync(() => 4, 4, () => throw new Exception("Do not reselect"),
            () => { frames++; return Task.CompletedTask; }, () => frames > 2, "Select Routes");
        Assert.Equal(1, frames);
    }

    [Fact]
    public async Task InventoryWaitsForStableLayoutInsideTheViewportNotJustItsTab()
    {
        var viewport = new Bounds(0, 0, 1280, 720);
        var wideTab = new Bounds(812, 12, 640, 696);
        var cell = new Bounds(1340, 208, 32, 32); // The old tab-only check passes.
        Assert.True(wideTab.Contains(cell));
        Observation[] frames = [new(false, default, default, viewport), new(true, cell, wideTab, viewport),
            new(true, cell, wideTab, viewport),
            new(true, new(650, 210, 32, 32), new(628, 12, 640, 696), viewport),
            new(true, new(650, 208, 32, 32), new(628, 12, 640, 696), viewport)];
        var frame = 0; var reveals = 0;
        await AcceptanceControlLayout.WaitAsync(() => frames[Math.Min(frame, frames.Length - 1)], () => reveals++,
            () => { frame++; return Task.CompletedTask; }, () => frame > 8, "InventoryGrid cell 10");
        Assert.Equal(5, frame); Assert.Equal(frame, reveals);
    }

    [Fact]
    public async Task LayoutTimeoutNamesTheControlAndActualViewportAndTabBounds()
    {
        var frames = 0;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => AcceptanceControlLayout.WaitAsync(
            () => new(true, new(1300, 10, 32, 32), new(800, 0, 600, 720), new(0, 0, 1280, 720)), () => { },
            () => { frames++; return Task.CompletedTask; }, () => frames == 3, "InventoryGrid cell 10"));
        Assert.Contains("InventoryGrid cell 10", failure.Message); Assert.Contains("Viewport", failure.Message);
        Assert.Contains("Clip", failure.Message); Assert.Contains("1300", failure.Message);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task HealingClosesTheInventoryPageAndClearsSelectionOnSuccessOrFailure(bool fail)
    {
        int? page = 4; var cleared = false; var restored = 0;
        async Task Run() => await AcceptanceControlLayout.OnPageAsync(() => page, next => {
            restored++; page = next; return Task.CompletedTask;
        }, () => { page = 1; if (fail) throw new InvalidOperationException("Potion rejected"); return Task.CompletedTask; }, () => cleared = true);
        if (fail) Assert.Equal("Potion rejected", (await Assert.ThrowsAsync<InvalidOperationException>(Run)).Message);
        else await Run();
        Assert.Equal(4, page); Assert.Equal(1, restored); Assert.True(cleared);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task QuickUseRestoresAClosedNativePanelEvenWhenTheActionFails(bool fail)
    {
        int? page = null;
        var cleared = false;
        Task Use() => AcceptanceControlLayout.OnPageAsync(() => page, expected => {
            Assert.True(cleared);
            Assert.Null(expected);
            page = expected;
            return Task.CompletedTask;
        }, () => {
            page = 1;
            return fail ? Task.FromException(new InvalidOperationException("Potion rejected")) : Task.CompletedTask;
        }, () => cleared = true);

        if (fail) await Assert.ThrowsAsync<InvalidOperationException>(Use);
        else await Use();
        Assert.Null(page);
        Assert.True(cleared);
    }

    [Fact]
    public async Task AnAlreadyOpenInventoryIsPreservedWithoutAnotherTabClick()
    {
        var cleared = false;
        await AcceptanceControlLayout.OnPageAsync(() => 1, _ => throw new Exception("Unexpected tab click"),
            () => Task.CompletedTask, () => cleared = true);
        Assert.True(cleared);
    }

    [Theory]
    [InlineData(960, 420)] [InlineData(1028, 480)] [InlineData(1280, 640)]
    public void ContentMinimumWidthCannotPushAnyInventoryColumnPastTheRightEdge(float viewport, float actualWidth)
    {
        var x = HudViewportLayout.SidePanelX(viewport, actualWidth);
        Assert.Equal(viewport - 12, x + actualWidth);
        for (var column = 0; column < 10; column++) {
            var cellCenter = x + 8 + (column + 0.5f) * (actualWidth - 16) / 10;
            Assert.InRange(cellCenter, 0, viewport - 1);
        }
    }

    [Theory]
    [InlineData(960, 600, 420, 1f, 540)]
    [InlineData(1028, 720, 480, 1f, 548)]
    [InlineData(1280, 720, 640, 1f, 640)]
    [InlineData(800, 360, 420, 0.75f, 485)]
    [InlineData(1920, 1080, 420, 1f, 1280)]
    public void NativeTabPanelUsesItsScaledMinimumWidthToKeepControlsInsideTheViewport(int viewportWidth,
        int viewportHeight, float contentWidth, float scale, float expectedX)
    {
        var (_, _, right) = NativeHudGeometry.Calculate((int)(viewportWidth / scale), (int)(viewportHeight / scale));
        var actualWidth = contentWidth * scale;
        var x = HudViewportLayout.NativeSidePanelX(viewportWidth, right.X * scale, actualWidth);
        Assert.Equal(expectedX, x);
        Assert.InRange(x + actualWidth, 0, viewportWidth);
    }

    [Fact]
    public void VisibleButUnlaidOutOrClippedControlsAreNotReady()
    {
        var viewport = new Bounds(0, 0, 1280, 720);
        Assert.False(new Observation(true, new(10, 10, 0, 0), viewport, viewport).Ready);
        Assert.False(new Observation(true, new(10, 10, 32, 32), new(20, 20, 100, 100), viewport).Ready);
    }
}
