using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeProjectileProjectionCollisionTests
{
    [Theory]
    [InlineData(32,0)] [InlineData(-32,0)] [InlineData(0,16)] [InlineData(0,-16)]
    [InlineData(32,16)] [InlineData(-32,16)] [InlineData(32,-16)] [InlineData(-32,-16)]
    public void EveryDirectionBacksOffToTheLastPositionInTheAlreadyValidTile(int vx, int vy)
    {
        var p = Moving(); p.VelocityX = vx << 16; p.VelocityY = vy << 16;
        var scene = Open(); var destination = Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene));
        scene.LevelGeometry[0].MissileBlockedCells.Add(destination.Y * 64 + destination.X);
        var held = AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 10000, scene);
        Assert.Equal((30,30), Tile(p, held)); Assert.NotEqual(new ClientPresentationPosition(30,30), held);
        // The native loop subtracts one 1/128-tick step until its render tile is the old tile.
        var progress = 128;
        while (Tile(p, At(p, progress)) != (30,30)) progress--;
        Assert.Equal(At(p, progress), held);
    }

    [Fact]
    public void BlockableChecksPositiveActorsButUnblockableStillChecksWalls()
    {
        var p = Moving(); var scene = Open();
        scene.Monsters.Add(new MonsterSnapshot { LevelId = 5, Alive = true, PositionX = 31, PositionY = 29 });
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        p.NativeMissileId = "NovaBall";
        Assert.Equal((31,29), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        scene.LevelGeometry[0].MissileBlockedCells.Add(29*64+31);
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        scene.LevelGeometry[0].MissileBlockedCells.Clear(); scene.Monsters.Clear(); p.NativeMissileId = "Firebolt";
        scene.Players.Add(new PlayerSnapshot { LevelId = 5, Life = 64, PositionX = 31, PositionY = 29 });
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void DeadPlayersHaveNoPositiveGridMarkerOnFloorsOrInOpenDoors(bool openDoor)
    {
        // Player::startKill calls FixPlrWalkTags: CouldMissileCollide sees no positive dPlayer marker.
        var p = Moving(); var scene = Open();
        var player = new PlayerSnapshot { LevelId = 5, Life = 0, PositionX = 31, PositionY = 29 };
        scene.Players.Add(player);
        if (openDoor) scene.Objects.Add(new ObjectSnapshot { LevelId = 5, PositionX = 31, PositionY = 29,
            NativeObjectId = 42, MissilePassable = true });
        Assert.Equal((31,29), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        player.Life = 64;
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        player.Life = 0; scene.LevelGeometry[0].MissileBlockedCells.Add(29*64+31);
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
    }

    [Fact]
    public void NegativeWalkMarkersAndWalkOnlyGeometryDoNotBlockNativeMissilePresentation()
    {
        var p = Moving(); var scene = Open(); scene.LevelGeometry[0].BlockedCells.Add(29*64+31);
        scene.Monsters.Add(new MonsterSnapshot { LevelId = 5, Alive = true, PositionX = 31, PositionY = 30,
            Moving = true, FuturePositionX = 31, FuturePositionY = 29 });
        scene.Players.Add(new PlayerSnapshot { LevelId = 5, Life = 64, PositionX = 32, PositionY = 29,
            CurrentAction = new() { Kind = PlayerActionKind.Move, DirectionX = -1 } });
        Assert.Equal((31,29), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
    }

    [Fact]
    public void ObjectsBoundariesAndUnknownGeometryStopPredictionButTheCurrentTileRemainsAuthorized()
    {
        var p = Moving(); var scene = Open();
        var door = new ObjectSnapshot { LevelId = 5, PositionX = 31, PositionY = 29, NativeObjectId = 42 };
        scene.Objects.Add(door);
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        door.MissilePassable = true;
        Assert.Equal((31,29), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        scene.LevelGeometry[0].Width = 31;
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101)));
        scene = Open(); scene.LevelGeometry[0].MissileBlockedCells.Add(30*64+30);
        Assert.Equal(new ClientPresentationPosition(30.125,29.875), AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 100.25, scene));
    }

    [Theory]
    [InlineData(48, 31, 30)] [InlineData(76, 32, 30)] [InlineData(81, 32, 30)] [InlineData(94, 32, 30)]
    public void NativeSecondaryObjectCellsAlsoPreventExtrapolation(uint type, int x, int y)
    {
        var p = Moving(); var scene = Open();
        var value = new ObjectSnapshot { LevelId = 5, NativeObjectId = type, PositionX = x, PositionY = y };
        scene.Objects.Add(value);
        Assert.Equal((30,30), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
        value.MissilePassable = true;
        Assert.Equal((31,29), Tile(p, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 101, scene)));
    }

    [Fact]
    public void DisabledLightningKeepsItsInheritedSpriteOffsetWithoutAdvancingIt()
    {
        var p = Moving(); p.NativeMissileId = "Lightning"; p.TraveledX = 16<<16; p.TraveledY = 4<<16;
        var point = AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 100);
        Assert.Equal(point, AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 10000, Open()));
        Assert.Equal(new ClientPresentationPosition(30.375,29.875), point);
    }

    [Fact]
    public void MovementDistributionMatchesEveryOpenNativeMissileRow()
    {
        var path = new DirectoryInfo(AppContext.BaseDirectory);
        while (path is not null && !File.Exists(Path.Combine(path.FullName, "assets/txtdata/missiles/misdat.tsv"))) path = path.Parent;
        Assert.NotNull(path);
        foreach (var line in File.ReadAllLines(Path.Combine(path.FullName, "assets/txtdata/missiles/misdat.tsv")).Skip(1)) {
            var row = line.Split('\t');
            var expected = row[7].Length == 0 ? NativeMissileMovement.Disabled : Enum.Parse<NativeMissileMovement>(row[7]);
            Assert.Equal(expected, AuthoritativeProjectilePositionProjection.MovementDistribution(new() { NativeMissileId = row[0] }));
        }
    }

    [Fact]
    public void RepeatedCollisionProjectionHasBoundedWorkAndAllocatesNothing()
    {
        var p = Moving(); var scene = Open(); scene.LevelGeometry[0].MissileBlockedCells.Add(29*64+31);
        Action<int> frame = _ => AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 100000, scene);
        HotPathAllocation.Warm(frame); Assert.Equal(0, HotPathAllocation.Measure(frame, 1024).Bytes);
    }

    private static Snapshot Open() => new() { LevelGeometry = { new LevelGeometrySnapshot { LevelId = 5, Width = 64, Height = 64 } } };
    private static ProjectileSnapshot Moving() => new() { LevelId = 5, PositionX = 30, PositionY = 30, StartX = 30, StartY = 30,
        VelocityX = 32<<16, RemainingTicks = 20, NativeMissileId = "Firebolt" };
    private static ClientPresentationPosition At(ProjectileSnapshot p, int progress)
    {
        var x = ((long)p.TraveledX + (long)p.VelocityX * progress / 128) >> 16;
        var y = ((long)p.TraveledY + (long)p.VelocityY * progress / 128) >> 16;
        return new(p.StartX + (2*y+x)/64d, p.StartY + (2*y-x)/64d);
    }
    private static (int X,int Y) Tile(ProjectileSnapshot p, ClientPresentationPosition point)
        => (p.StartX+(int)Math.Round(point.X-p.StartX, MidpointRounding.AwayFromZero), p.StartY+(int)Math.Round(point.Y-p.StartY, MidpointRounding.AwayFromZero));
}
