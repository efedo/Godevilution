using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeSceneVisibilityTests
{
    [Fact]
    public void NativeRaysMarkWallsButRevealOnlyClearRegionsAndFollowTheLocalAndRemoteViewers()
    {
        const int width = 8, height = 7;
        var geometry = new LevelGeometrySnapshot { LevelId = 5, Width = width, Height = height };
        geometry.NativePieceLayer.AddRange(Enumerable.Repeat(1U, width * height));
        for (var row = 0; row < height; row++) {
            geometry.NativeVisionBlockedCells.Add(row * width + 3);
            for (var column = 0; column < width; column++)
                geometry.NativeTransparency.Add(column < 3 ? 1U : 2U);
        }
        var vision = new NativeSceneVisibility();
        var hero = new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 2, PositionY = 3, LightRadius = 10, Life = 64 };
        var peer = new PlayerSnapshot { EntityId = 2, LevelId = 5, PositionX = 5, PositionY = 3, LightRadius = 10, Life = 64 };
        Assert.True(vision.Update(geometry, [hero], 5, 1));
        Assert.True(vision.IsLit(3, 3));  // The wall itself lies on a lit ray.
        Assert.False(vision.IsLit(4, 3));
        Assert.True(vision.IsTransparent(0, 0)); // Region-wide, independent of actor visibility.
        Assert.False(vision.IsTransparent(3, 3)); // The wall never reveals its region.
        Assert.True(vision.Update(geometry, [hero, peer], 5, 1));
        Assert.True(vision.IsTransparent(3, 3));
        Assert.False(vision.IsLit(5, 3)); // Remote viewers reveal regions but never set Lit.
        Assert.False(vision.Update(geometry, [hero, peer], 5, 1));
        Assert.True(vision.Update(geometry, [hero], 5, 1));
        Assert.False(vision.IsTransparent(3, 3));
        hero.PositionX = 4;
        Assert.True(vision.Update(geometry, [hero], 5, 1));
        Assert.True(vision.IsTransparent(3, 3));
        Assert.True(vision.IsLit(4, 3));
        Assert.False(vision.IsTransparent(0, 0));
        Assert.True(vision.Update(null, [hero], 0, 1));
        Assert.True(vision.IsLit(0, 0));
        Assert.False(vision.IsTransparent(3, 3));
    }

    [Fact]
    public void DiabloDeathRevealsHisTileAndPansTheCameraFromTheLocalPlayer()
    {
        var geometry = new LevelGeometrySnapshot { LevelId = 16, Width = 32, Height = 32 };
        geometry.NativePieceLayer.AddRange(Enumerable.Repeat(1U, 32 * 32));
        var viewer = new PlayerSnapshot { EntityId = 1, LevelId = 16, PositionX = 23, PositionY = 1, LightRadius = 2 };
        var boss = new MonsterSnapshot { EntityId = 5, LevelId = 16, NativeMonsterType = 110, PositionX = 4, PositionY = 16 };
        var snapshot = new Snapshot { Tick = 90, Players = { viewer }, Monsters = { boss } };
        var visibility = new NativeSceneVisibility();
        visibility.Update(geometry, snapshot.Players, 16, 1);
        Assert.False(visibility.IsLit(4, 16));
        Assert.Null(NativeDiabloPresentation.Camera(snapshot, viewer));
        snapshot.VictoryTriggered = true;
        snapshot.NativeDiabloEndingTick = 227; // Three native MonsterDeath updates have completed.
        var dying = Assert.IsType<MonsterSnapshot>(NativeDiabloPresentation.DyingBoss(snapshot, 16));
        Assert.True(visibility.Update(geometry, snapshot.Players, 16, 1, (dying.PositionX, dying.PositionY)));
        Assert.True(visibility.IsLit(4, 16));
        Assert.Equal(new ClientPresentationPosition(20, 4), NativeDiabloPresentation.Camera(snapshot, viewer));
        snapshot.Tick = 227;
        Assert.Equal(new ClientPresentationPosition(4, 16), NativeDiabloPresentation.Camera(snapshot, viewer));
        viewer.LevelId = 15;
        Assert.Null(NativeDiabloPresentation.Camera(snapshot, viewer));
        Assert.True(visibility.Update(geometry, [], 16, 1));
        Assert.False(visibility.IsLit(4, 16));
    }

    [Fact]
    public void ReopenedPathAndBlockedCornerFollowTheNativeVisionPass()
    {
        var geometry = new LevelGeometrySnapshot { LevelId = 1, Width = 3, Height = 3 };
        geometry.NativePieceLayer.AddRange(Enumerable.Repeat(1U, 9));
        geometry.NativeTransparency.AddRange([0U, 0, 0, 0, 4, 4, 0, 4, 4]);
        geometry.NativeVisionBlockedCells.AddRange([1, 3]);
        var viewer = new PlayerSnapshot { EntityId = 1, LevelId = 1, LightRadius = 10 };
        var visibility = new NativeSceneVisibility();
        visibility.Update(geometry, [viewer], 1, 1);
        Assert.False(visibility.IsLit(1, 1));
        Assert.False(visibility.IsTransparent(1, 1));
        var opened = geometry.Clone();
        opened.NativeVisionBlockedCells.Remove(3);
        Assert.True(visibility.Update(opened, [viewer], 1, 1));
        Assert.True(visibility.IsLit(1, 1));
        Assert.True(visibility.IsTransparent(1, 1));
    }
}
