using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class SmoothLightingDiscontinuityTests
{
    [Theory]
    [InlineData(PlayerActionKind.Cast)] [InlineData(PlayerActionKind.LevelTransition)] [InlineData(PlayerActionKind.Unspecified)]
    public void SameFloorTeleportPhasingOrWarpCutsToTheDestinationImmediately(PlayerActionKind kind)
    {
        var scene = Scene(); var world = Start(scene);
        Assert.Equal(0, world.LightTestSample(10, 10)); Assert.Equal(15, world.LightTestSample(38, 10));
        scene.Players[0].PositionX = 38;
        scene.Players[0].CurrentAction = kind == PlayerActionKind.Unspecified ? null : new() { Kind = kind, StartedAtTick = 101, EndTick = 108 };
        world.AdvanceLightTest(View(), tick: 101);
        Assert.Equal(1, world.LightTestBlend);
        Assert.Equal(0, world.LightTestSample(38, 10)); Assert.Equal(15, world.LightTestSample(10, 10));
    }

    [Theory]
    [InlineData(PlayerActionKind.Unspecified)] [InlineData(PlayerActionKind.Cast)] [InlineData(PlayerActionKind.LevelTransition)]
    public void AOneTileAuthoritativeCorrectionWithoutAWalkAlsoCuts(PlayerActionKind kind)
    {
        var scene = Scene(); var world = Start(scene);
        scene.Players[0].PositionX = 11;
        scene.Players[0].CurrentAction = kind == PlayerActionKind.Unspecified ? null : new() { Kind = kind, StartedAtTick = 101, EndTick = 108 };
        world.AdvanceLightTest(View(), tick: 101);
        Assert.Equal(1, world.LightTestBlend);
        Assert.Equal(world.LightTestLevelAt(10, 10), world.LightTestSample(10, 10));
        Assert.Equal(0, world.LightTestSample(11, 10));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void AppearingOrDisappearingSourcesCutEvenIfTheNativeTargetMapDidNotChange(bool appearing)
    {
        var scene = Scene();
        if (!appearing) { var extra = scene.Projectiles[0].Clone(); extra.EntityId = 101; scene.Projectiles.Add(extra); }
        var world = Start(scene);
        foreach (var missile in scene.Projectiles) missile.PositionX = 31;
        world.AdvanceLightTest(View(), tick: 101); world.AdvanceLightTest(View(), tick: 101.5);
        Assert.Equal(0.5f, world.LightTestBlend);
        var target = world.LightTestLevelAt(30, 30); Assert.NotEqual((float)target, world.LightTestSample(30, 30));
        if (appearing) { var extra = scene.Projectiles[0].Clone(); extra.EntityId = 101; scene.Projectiles.Add(extra); }
        else scene.Projectiles.RemoveAt(1);
        world.AdvanceLightTest(View(), tick: 101.5);
        Assert.Equal(1, world.LightTestBlend); Assert.Equal(target, world.LightTestSample(30, 30));
    }

    [Fact]
    public void ReplacingASourceWithTheSameKindCountAndPositionCutsAnActiveBlend()
    {
        var scene = Scene(); var world = Start(scene);
        scene.Projectiles[0].PositionX = 31;
        world.AdvanceLightTest(View(), tick: 101); world.AdvanceLightTest(View(), tick: 101.5);
        Assert.Equal(0.5f, world.LightTestBlend);
        scene.Projectiles[0].EntityId = 101;
        world.AdvanceLightTest(View(), tick: 101.5);
        Assert.Equal(1, world.LightTestBlend); Assert.Equal(world.LightTestLevelAt(30, 30), world.LightTestSample(30, 30));
    }

    [Theory]
    [InlineData(1, 0, false)] [InlineData(-1, 0, false)] [InlineData(1, -4, false)]
    [InlineData(1, 1, true)] [InlineData(2, -7, true)] [InlineData(2, 0, true)]
    public void MissileStepLimitIncludesTheNativeLightOffset(int dx, int offset, bool cut)
    {
        var scene = Scene(); var world = Start(scene);
        scene.Projectiles[0].PositionX += dx; scene.Projectiles[0].NativeAnimation.LightOffsetX = offset;
        world.AdvanceLightTest(View(), tick: 101);
        Assert.Equal(cut ? 1f : 0f, world.LightTestBlend);
        if (cut) Assert.Equal(world.LightTestLevelAt(30, 30), world.LightTestSample(30, 30));
    }

    [Fact]
    public void CompletingAKnownWalkOntoItsReservedTileStillBlendsNormally()
    {
        var scene = Scene(); var player = scene.Players[0];
        player.CurrentAction = new() { Kind = PlayerActionKind.Move, DirectionX = 1,
            StartedAtTick = 100, EffectTick = 108, EndTick = 108 };
        var world = Start(scene);
        world.AdvanceLightTest(View(), new ClientPresentationPosition(10.5, 10), 104);
        Assert.Equal(0, world.LightTestBlend);
        player.PositionX = 11; player.CurrentAction = null;
        world.AdvanceLightTest(View(), new ClientPresentationPosition(11, 10), 108);
        Assert.Equal(0, world.LightTestBlend);
        world.AdvanceLightTest(View(), new ClientPresentationPosition(11, 10), 108.5);
        Assert.Equal(0.5f, world.LightTestBlend);
    }

    [Fact]
    public void ReadmissionOnTheSameFloorCutsAnActiveBlendEvenWhenAllSourcesMatch()
    {
        var scene = Scene(); var world = Start(scene);
        scene.Projectiles[0].PositionX = 31;
        world.AdvanceLightTest(View(), tick: 101); world.AdvanceLightTest(View(), tick: 101.5);
        Assert.Equal(0.5f, world.LightTestBlend);
        // Enter through the same production epoch-reset hook used by SetSnapshot on resume.
        world.BeginLightTest(scene.Clone()); world.AdvanceLightTest(View(), tick: 101.5);
        Assert.Equal(1, world.LightTestBlend); Assert.Equal(world.LightTestLevelAt(30, 30), world.LightTestSample(30, 30));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void StaticObjectAndPortalRelocationsCutEvenAtOneTile(bool portal)
    {
        var scene = Scene();
        if (portal) scene.Portals.Add(new PortalSnapshot { PortalId = 200, OwnerEntityId = 1, Bidirectional = true,
            RemainingTicks = 1, SourceLevelId = 5, SourcePositionX = 30, SourcePositionY = 30, DestinationLevelId = 0 });
        else scene.Objects.Add(new ObjectSnapshot { EntityId = 200, NativeObjectId = 44, LevelId = 5, PositionX = 30, PositionY = 30 });
        var world = Start(scene);
        if (portal) scene.Portals[0].SourcePositionX++;
        else scene.Objects[0].PositionX++;
        world.AdvanceLightTest(View(), tick: 101);
        Assert.Equal(1, world.LightTestBlend);
    }

    private static WorldPresentation Start(Snapshot scene)
    {
        var world = new WorldPresentation(); world.BeginLightTest(scene); world.SetSmoothLighting(true); world.AdvanceLightTest(View(), tick: 100);
        return world;
    }
    private static NativeSceneViewport View() => NativeSceneViewport.Create(808, 520, 48, 48, 15, 15);
    private static Snapshot Scene() => new() { Tick = 100,
        Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 10, PositionY = 10, LightRadius = 7, Life = 6400 } },
        Projectiles = { new ProjectileSnapshot { EntityId = 100, LevelId = 5, PositionX = 30, PositionY = 30, NativeAnimation = new() { LightRadius = 8 } } },
    };
}
