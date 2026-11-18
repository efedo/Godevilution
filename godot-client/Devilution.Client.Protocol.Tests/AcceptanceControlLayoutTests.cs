using Devilution.Client.Acceptance;
using Xunit;
using Bounds = Devilution.Client.Acceptance.AcceptanceControlLayout.Bounds;
using Observation = Devilution.Client.Acceptance.AcceptanceControlLayout.Observation;

namespace Devilution.Client.Protocol.Tests;

public sealed class AcceptanceControlLayoutTests
{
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
        var page = 4; var cleared = false; var restored = 0;
        async Task Run() => await AcceptanceControlLayout.OnPageAsync(() => page, next => {
            restored++; page = next; return Task.CompletedTask;
        }, () => { page = 1; if (fail) throw new InvalidOperationException("Potion rejected"); return Task.CompletedTask; }, () => cleared = true);
        if (fail) Assert.Equal("Potion rejected", (await Assert.ThrowsAsync<InvalidOperationException>(Run)).Message);
        else await Run();
        Assert.Equal(4, page); Assert.Equal(1, restored); Assert.True(cleared);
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

    [Fact]
    public void VisibleButUnlaidOutOrClippedControlsAreNotReady()
    {
        var viewport = new Bounds(0, 0, 1280, 720);
        Assert.False(new Observation(true, new(10, 10, 0, 0), viewport, viewport).Ready);
        Assert.False(new Observation(true, new(10, 10, 32, 32), new(20, 20, 100, 100), viewport).Ready);
    }
}
