using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeDungeonLightSourceTests
{
    [Theory]
    [InlineData(0U,5)] [InlineData(3U,5)] [InlineData(8U,5)] [InlineData(9U,5)] [InlineData(26U,5)]
    [InlineData(65U,5)] [InlineData(91U,5)] [InlineData(87U,3)]
    [InlineData(44U,8)] [InlineData(45U,8)] [InlineData(46U,8)] [InlineData(47U,8)]
    [InlineData(10U,-1)] [InlineData(53U,-1)] [InlineData(59U,-1)]
    public void VanillaObjectRadiiMatchAddObjectLightAndProcessObjects(uint type, int radius)
        => Assert.Equal(radius, NativeDungeonLightSources.ObjectRadius(type));

    [Fact]
    public void SourcesUseTheLocalLightRadiusAndIgnoreOtherFloorsAndDestroyedObjects()
    {
        var snapshot = Scene();
        snapshot.Players.Add(new PlayerSnapshot { EntityId = 2, LevelId = 5, PositionX = 20, PositionY = 20, LightRadius = 15 });
        snapshot.Objects.Add(new ObjectSnapshot { LevelId = 5, NativeObjectId = 44, PositionX = 11, PositionY = 10 });
        snapshot.Objects.Add(new ObjectSnapshot { LevelId = 4, NativeObjectId = 44, PositionX = 15, PositionY = 10 });
        snapshot.Objects.Add(new ObjectSnapshot { LevelId = 5, NativeObjectId = 8, PositionX = 12, PositionY = 10, Destroyed = true });
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(snapshot, 5, 1, sources);
        Assert.Equal(2, sources.Count);
        Assert.Equal(new(NativeLightSourceKind.Player, 10, 10, 7), sources[0]);
        Assert.Equal(new(NativeLightSourceKind.Object, 11, 10, 8), sources[1]);
    }

    [Fact]
    public void UniqueAndBerserkMonstersHaveNativeRadiusThreeButOrdinaryMonstersDoNotEmit()
    {
        var snapshot = Scene();
        snapshot.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 5, PositionX = 12, PositionY = 10, Alive = true, IsUnique = true });
        snapshot.Monsters.Add(new MonsterSnapshot { EntityId = 12, LevelId = 5, PositionX = 13, PositionY = 10, Alive = true, IsBerserked = true });
        snapshot.Monsters.Add(new MonsterSnapshot { EntityId = 13, LevelId = 5, PositionX = 14, PositionY = 10, Alive = true });
        snapshot.Corpses.Add(new CorpseSnapshot { EntityId = 14, LevelId = 5, PositionX = 15, PositionY = 10,
            NativeMonsterType = 34, NativeUniqueType = 0, Direction = 0, Animation = new MonsterAnimationSnapshot { Graphic = MonsterGraphic.Death, FrameCount = 20, TicksPerFrame = 1 } });
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(snapshot, 5, 1, sources);
        Assert.Equal(4, sources.Count);
        foreach (var source in sources.Skip(1)) { Assert.Equal(NativeLightSourceKind.Monster, source.Kind); Assert.Equal(3, source.Radius); }
    }

    [Fact]
    public void LocalFractionalMovementUsesTheSameVisualPositionAsTheSpriteAndEightSubtileUnits()
    {
        var snapshot = Scene(); var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(snapshot, 5, 1, sources, new ClientPresentationPosition(10.375, 9.875));
        Assert.Equal(new(NativeLightSourceKind.Player, 10, 9, 7, 3, 7), Assert.Single(sources));
    }

    [Fact]
    public void TownHasNoDungeonSourcesAndOldPlayerSnapshotsKeepTheNativeDefaultRadius()
    {
        var snapshot = Scene(); snapshot.Players[0].LightRadius = 0;
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(snapshot, 5, 1, sources); Assert.Equal(10, Assert.Single(sources).Radius);
        NativeDungeonLightSources.CollectKnown(snapshot, 0, 1, sources); Assert.Empty(sources);
    }

    [Fact]
    public void DynamicLightsOnSolidTilesAreSkippedButStaticWallTorchesRemainPreLit()
    {
        var snapshot = Scene();
        snapshot.Objects.Add(new ObjectSnapshot { LevelId = 5, NativeObjectId = 44, PositionX = 11, PositionY = 10 });
        snapshot.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 5, PositionX = 12, PositionY = 10, Alive = true, IsUnique = true });
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(snapshot, 5, 1, sources, solidCells: new HashSet<int> { 330, 331, 332 }, width: 32);
        Assert.Equal(new(NativeLightSourceKind.Object, 11, 10, 8), Assert.Single(sources));
    }

    [Fact]
    public void WarmCollectionAndLightingUpdateAllocateNoManagedBytes()
    {
        var snapshot = Scene();
        snapshot.Objects.Add(new ObjectSnapshot { LevelId = 5, NativeObjectId = 8, PositionX = 12, PositionY = 10 });
        var sources = new List<NativeLightSource>(128); var field = new NativeDungeonLighting(32, 32);
        Action<int> update = i => {
            NativeDungeonLightSources.CollectKnown(snapshot, 5, i, sources);
            field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        };
        HotPathAllocation.Warm(update);
        Assert.Equal(0, HotPathAllocation.Measure(update, 128).Bytes);
    }

    private static Snapshot Scene()
    {
        var snapshot = new Snapshot { Tick = 1 };
        snapshot.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 10, PositionY = 10, Life = 6400, LightRadius = 7 });
        return snapshot;
    }
}
