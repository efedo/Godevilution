using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Devilution.Protocol;
using Google.Protobuf;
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

    /** zc2 Chamber of Bone: only the lair collected sources, so the other set levels were black and hid their objects. */
    [Theory]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.LeoricLevelId)]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.BoneChamberLevelId)]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.PoisonedWaterLevelId)]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.BetrayerLevelId)]
    public void EverySetLevelIsLitAroundTheHero(uint level)
    {
        var snapshot = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = level, PositionX = 51, PositionY = 38, LightRadius = 10 } } };
        snapshot.Objects.Add(new ObjectSnapshot { LevelId = level, NativeObjectId = 44, PositionX = 60, PositionY = 38 });
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(snapshot, level, 1, sources);
        Assert.Equal(2, sources.Count);
        var field = new NativeDungeonLighting(112, 112);
        field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.True(NativeActorLighting.Object(42).Resolve(field.At(50, 38)).Visible);
        Assert.Equal(NativeDungeonLighting.Darkness, field.At(5, 5));
    }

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
    public void AnExpiredUniqueDeathCursorKeepsItsNativeRadiusThreeLightIncludingUniqueRowZero()
    {
        var scene = Scene(); var sources = new List<NativeLightSource>(); var field = new NativeDungeonLighting(48, 48);
        var corpse = new CorpseSnapshot { EntityId = 20, LevelId = 5, PositionX = 30, PositionY = 30,
            NativeMonsterType = 34, NativeUniqueType = 0,
            Animation = new() { Graphic = MonsterGraphic.Death, FrameCount = 20, TicksPerFrame = 1 } };
        scene.Corpses.Add(corpse);
        NativeDungeonLightSources.CollectKnown(scene, 5, 1, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        var before = field.Levels.ToArray();
        corpse.Animation = null;
        var restored = Snapshot.Parser.ParseFrom(scene.ToByteArray());
        NativeDungeonLightSources.CollectKnown(restored, 5, 1000, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.Contains(new(NativeLightSourceKind.Monster, 30, 30, 3), sources); Assert.Equal(before, field.Levels.ToArray());
        restored.Corpses[0].ClearNativeUniqueType();
        NativeDungeonLightSources.CollectKnown(restored, 5, 1001, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.Equal(15, field.At(30, 30));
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

    [Theory]
    [InlineData(1U)] [InlineData(4U)] [InlineData(8U)] [InlineData(15U)]
    public void MissileRadiusSurvivesTheWireAndClientAdmissionWithoutGuessingItsVisual(uint radius)
    {
        var snapshot = Scene();
        snapshot.Players[0].LifeMaximum = snapshot.Players[0].Life;
        snapshot.Projectiles.Add(new ProjectileSnapshot {
            EntityId = 20, SourceEntityId = 1, LevelId = 5, PositionX = 30, PositionY = 30,
            SpellId = 1, RemainingTicks = 30, Behavior = (int)AuthoritativeProjectileBehavior.Firebolt,
            NativeAnimation = new() { Graphic = 1, FrameCount = 14, TicksPerFrame = 1, LightRadius = radius, LightOffsetX = 3, LightOffsetY = -2 },
        });
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: Snapshot.Parser.ParseFrom(snapshot.ToByteArray())));
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(model.Snapshot!, 5, 1, sources);
        Assert.Equal(new(NativeLightSourceKind.Missile, 30, 30, (int)radius, 3, -2), sources.Single(source => source.Kind == NativeLightSourceKind.Missile));
    }

    [Fact]
    public void MissingZeroForeignAndMalformedMissileLightMetadataEmitNothing()
    {
        var snapshot = Scene();
        snapshot.Projectiles.Add(new ProjectileSnapshot { LevelId = 5, NativeVisual = NativeProjectileVisual.Firebolt });
        snapshot.Projectiles.Add(new ProjectileSnapshot { LevelId = 5, NativeAnimation = new() { LightRadius = 0 } });
        snapshot.Projectiles.Add(new ProjectileSnapshot { LevelId = 4, NativeAnimation = new() { LightRadius = 8 } });
        snapshot.Projectiles.Add(new ProjectileSnapshot { LevelId = 5, NativeAnimation = new() { LightRadius = uint.MaxValue } });
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(snapshot, 5, 1, sources);
        Assert.Equal(NativeLightSourceKind.Player, Assert.Single(sources).Kind);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)]
    public void FireArrowLightKeepsTheServerOffsetAcrossFlightAndImpactDespiteNonzeroTravel(int phase)
    {
        var scene = Scene(); var sources = new List<NativeLightSource>();
        var missile = new ProjectileSnapshot { EntityId = 20, LevelId = 5, PositionX = 31, PositionY = 30,
            StartX = 30, StartY = 30, TraveledX = 24 << 16, TraveledY = 4 << 16,
            Phase = phase, NativeMissileId = "FireArrow", VelocityX = 8 << 16, RemainingTicks = 8,
            NativeAnimation = new() { LightRadius = 8, LightOffsetX = -4, LightOffsetY = -2 } };
        scene.Projectiles.Add(missile);
        var decoded = Snapshot.Parser.ParseFrom(scene.ToByteArray());
        foreach (var tick in new[] { 1d, 1.5d, 20d }) {
            NativeDungeonLightSources.CollectKnown(decoded, 5, tick, sources);
            Assert.Equal(new(NativeLightSourceKind.Missile, 31, 30, 8, -4, -2), sources.Single(source => source.Kind == NativeLightSourceKind.Missile));
        }
    }

    [Fact]
    public void StationaryLightningLightHasZeroOffsetEvenWhenItsSpriteInheritsTheParentTravel()
    {
        var scene = Scene(); var sources = new List<NativeLightSource>();
        scene.Projectiles.Add(new ProjectileSnapshot { EntityId = 20, LevelId = 5, PositionX = 31, PositionY = 30,
            NativeMissileId = "Lightning", StartX = 30, StartY = 30, TraveledX = 24 << 16, TraveledY = 4 << 16,
            VelocityX = 32 << 16, NativeAnimation = new() { LightRadius = 4 } });
        NativeDungeonLightSources.CollectKnown(scene, 5, 2, sources);
        Assert.Equal(new(NativeLightSourceKind.Missile, 31, 30, 4), sources.Single(source => source.Kind == NativeLightSourceKind.Missile));
    }

    [Fact]
    public void NegativeLightOffsetsAreTakenFromTheWireInsteadOfReconstructedFromSpriteCoordinates()
    {
        var scene = Scene(); var sources = new List<NativeLightSource>();
        scene.Projectiles.Add(new ProjectileSnapshot { EntityId = 20, LevelId = 5, PositionX = 30, PositionY = 30, StartX = 30, StartY = 30,
            TraveledX = 7 << 16, TraveledY = -1 << 16,
            NativeAnimation = new() { LightRadius = 8, LightOffsetX = -3, LightOffsetY = 2 } });
        NativeDungeonLightSources.CollectKnown(scene, 5, scene.Tick, sources);
        Assert.Equal(new(NativeLightSourceKind.Missile, 30, 30, 8, -3, 2), sources.Single(source => source.Kind == NativeLightSourceKind.Missile));
    }

    [Fact]
    public void ImpactRadiusChangesAndMissileRemovalRestoreThePreviousLightField()
    {
        var scene = Scene(); var sources = new List<NativeLightSource>(); var field = new NativeDungeonLighting(48, 48);
        var missile = new ProjectileSnapshot { LevelId = 5, PositionX = 30, PositionY = 30, NativeAnimation = new() { LightRadius = 8 } };
        NativeDungeonLightSources.CollectKnown(scene, 5, 1, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        var baseline = field.Levels.ToArray();
        scene.Projectiles.Add(missile);
        NativeDungeonLightSources.CollectKnown(scene, 5, 1, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.Equal(10, field.At(36, 30));
        missile.Phase = 1; missile.NativeAnimation.LightRadius = 4;
        NativeDungeonLightSources.CollectKnown(scene, 5, 1, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.Equal(15, field.At(36, 30)); Assert.Equal(0, field.At(30, 30));
        scene.Projectiles.Clear();
        NativeDungeonLightSources.CollectKnown(scene, 5, 1, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.Equal(baseline, field.Levels.ToArray());
    }

    [Fact]
    public void WarmCollectionAndLightingUpdateAllocateNoManagedBytes()
    {
        var snapshot = Scene();
        snapshot.Objects.Add(new ObjectSnapshot { LevelId = 5, NativeObjectId = 8, PositionX = 12, PositionY = 10 });
        snapshot.Projectiles.Add(new ProjectileSnapshot { LevelId = 5, EntityId = 20, PositionX = 13, PositionY = 10, NativeAnimation = new() { LightRadius = 4 } });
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
