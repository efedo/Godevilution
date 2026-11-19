using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeSceneDrawOrderTests
{
    [Theory]
    [InlineData(1, false, NativeSceneActorPhase.Object)]
    [InlineData(1, true, NativeSceneActorPhase.BackgroundObject)]
    [InlineData(42, false, NativeSceneActorPhase.Object)]
    [InlineData(42, true, NativeSceneActorPhase.BackgroundObject)]
    [InlineData(75, true, NativeSceneActorPhase.BackgroundObject)]
    [InlineData(5, true, NativeSceneActorPhase.Object)]
    [InlineData(30, false, NativeSceneActorPhase.BackgroundObject)]
    [InlineData(58, false, NativeSceneActorPhase.Object)]
    [InlineData(58, true, NativeSceneActorPhase.BackgroundObject)]
    [InlineData(59, false, NativeSceneActorPhase.BackgroundObject)]
    [InlineData(63, false, NativeSceneActorPhase.BackgroundObject)]
    [InlineData(67, false, NativeSceneActorPhase.BackgroundObject)]
    public void ObjectPreDrawTracksNativeInitializationAndOperations(uint type, bool operated, NativeSceneActorPhase expected)
    {
        var obj = new ObjectSnapshot { NativeObjectId = type, Activated = operated, MissilePassable = operated };
        if (type is 1 or 2) obj.CathedralDoor = new() { PreDraw = operated };
        Assert.Equal(expected, NativeSceneDrawOrder.Object(obj));
    }

    [Fact]
    public void NativeForegroundPhasesPlaceAnOpenedDoorAndItemBehindThePlayer()
    {
        Assert.Equal(NativeSceneActorPhase.DeadPlayer, NativeSceneDrawOrder.Player(new()));
        Assert.Equal(NativeSceneActorPhase.Player, NativeSceneDrawOrder.Player(new() { Life = 64 }));
        Assert.True(NativeSceneActorPhase.BackgroundMissile < NativeSceneActorPhase.Corpse);
        Assert.True(NativeSceneActorPhase.Corpse < NativeSceneActorPhase.BackgroundObject);
        Assert.True(NativeSceneActorPhase.BackgroundObject < NativeSceneDrawOrder.Item(false));
        Assert.True(NativeSceneDrawOrder.Item(false) < NativeSceneActorPhase.DeadPlayer);
        Assert.True(NativeSceneActorPhase.Player < NativeSceneActorPhase.Monster);
        Assert.True(NativeSceneActorPhase.Monster < NativeSceneActorPhase.Missile);
        Assert.True(NativeSceneActorPhase.Object < NativeSceneDrawOrder.Item(true));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void EastCellComesBeforeTheWallOnlyWithAnOpenRearAndAContinuousWall(bool backBlocked, bool isolated, bool swaps)
    {
        var order = NativeSceneCatalog.ResolveIsometricCellOrder(6, 6);
        bool Wall(int x, int y) => (x, y) == (2, 3) || !isolated && (x, y) == (3, 3);
        bool Solid(int x, int y) => Wall(x, y) || backBlocked && (x, y) == (2, 2);
        var wallRank = Array.IndexOf(order.ToArray(), (2, 3));
        var eastRank = Array.IndexOf(order.ToArray(), (3, 2));
        Assert.Equal(wallRank + 1, eastRank);
        var eastFirst = NativeSceneDrawOrder.DrawEastFirst(2, 3, 6, Wall, Solid);
        Assert.Equal(swaps, NativeSceneDrawOrder.ContentRank(eastRank, eastFirst)
            < NativeSceneDrawOrder.ContentRank(wallRank, false));
    }

    [Fact]
    public void NativeEastLookaheadIncludesAnEndpointAtTheExactRightViewportEdge()
    {
        Assert.Equal(4, NativeSceneDrawOrder.EastLookaheadLimit(112, 272));
        Assert.Equal(3, NativeSceneDrawOrder.EastLookaheadLimit(112.25, 272));
        // Two consecutive lookaheads still draw each cell once: east, wall, next east.
        Assert.Equal([10, 11, 12], new[] {
            NativeSceneDrawOrder.ContentRank(6, true), NativeSceneDrawOrder.ContentRank(5, false),
            NativeSceneDrawOrder.ContentRank(7, true),
        });
    }

    [Theory]
    [InlineData(0x00, NativeSceneTileType.Square, 3, false, NativeWallMask.Solid)]
    [InlineData(0x08, NativeSceneTileType.Square, 3, false, NativeWallMask.Transparent)]
    [InlineData(0x08, NativeSceneTileType.LeftTrapezoid, 0, false, NativeWallMask.Solid)]
    [InlineData(0x18, NativeSceneTileType.LeftTrapezoid, 0, false, NativeWallMask.Left)]
    [InlineData(0x28, NativeSceneTileType.RightTrapezoid, 1, false, NativeWallMask.Right)]
    [InlineData(0x38, NativeSceneTileType.LeftTriangle, 0, false, NativeWallMask.Solid)]
    [InlineData(0x38, NativeSceneTileType.RightTriangle, 1, false, NativeWallMask.Solid)]
    [InlineData(0x38, NativeSceneTileType.TransparentSquare, 0, true, NativeWallMask.Solid)]
    public void WallMaskUsesSolFlagsBaseSlotTypeAndOpaqueFoliage(int sol, NativeSceneTileType type, int slot, bool foliage, NativeWallMask expected)
        => Assert.Equal(expected, NativeWallTransparency.Mask((byte)sol, type, slot, foliage));

    [Fact]
    public void NativeDunPrefixLeavesTheLowerWallSolidAndBlendsOnlyTheCorrectSideAtTheUpperEdge()
    {
        Assert.False(NativeWallTransparency.Blends(NativeWallMask.Left, 0, 16));
        Assert.True(NativeWallTransparency.Blends(NativeWallMask.Left, 0, 17));
        Assert.True(NativeWallTransparency.Blends(NativeWallMask.Left, 29, 31));
        Assert.False(NativeWallTransparency.Blends(NativeWallMask.Left, 30, 31));
        Assert.False(NativeWallTransparency.Blends(NativeWallMask.Right, 31, 16));
        Assert.True(NativeWallTransparency.Blends(NativeWallMask.Right, 31, 17));
        Assert.False(NativeWallTransparency.Blends(NativeWallMask.Right, 1, 31));
        Assert.True(NativeWallTransparency.Blends(NativeWallMask.Right, 2, 31));
    }
}
