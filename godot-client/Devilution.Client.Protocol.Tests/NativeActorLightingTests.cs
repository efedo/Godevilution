using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeActorLightingTests
{
    [Fact]
    public void LocalPlayerNeverDimsDuringASouthwardWalkAndRemotePlayersSubtractFiveLevels()
    {
        var scene = Scene(); var local = scene.Players[0];
        local.CombatMode = PlayerCombatMode.WalkSouthwards;
        local.CurrentAction = new() { Kind = PlayerActionKind.Move, DirectionX = 1, DirectionY = 1 };
        var world = new WorldPresentation(); world.BeginLightTest(scene); world.AdvanceLightTest(View());
        world.AddLightPlayerProbe(local);
        world.AddLightPlayerProbe(new PlayerSnapshot { EntityId = 2, PositionX = 10, PositionY = 10 });
        world.AddLightProbe(3, default); // A floor item in the same render cell keeps its own light.
        for (byte light = 0; light < 16; light++) {
            world.AdvanceLightProbes(light);
            Assert.True(world.LightProbe(1).FullBright);
            Assert.False(world.LightProbe(2).FullBright); Assert.Equal(-5, world.LightProbe(2).Bias);
            Assert.False(world.LightProbe(3).FullBright); Assert.Equal(0, world.LightProbe(3).Bias);
            Assert.Equal(Math.Max(light - 5, 0), NativeActorLighting.Player(false).Resolve(light).Level(light));
        }
        Assert.Equal(16, world.LightProbe(1).Draws); Assert.Equal(2, world.LightProbe(1).Uniforms);
    }

    [Fact]
    public void MonsterTranslationsAndInfravisionUseTheirNativeUnshadedBranches()
    {
        var scene = Scene(); scene.Players[0].StatusEffects.Add(new StatusEffectSnapshot { Behavior = StatusEffectBehavior.Infravision, RemainingTicks = 10 });
        var world = new WorldPresentation(); world.BeginLightTest(scene); world.AdvanceLightTest(View());
        world.AddLightMonsterProbe(new MonsterSnapshot { EntityId = 4, PositionX = 10, PositionY = 10 });
        world.AddLightMonsterProbe(new MonsterSnapshot { EntityId = 5, PositionX = 10, PositionY = 10, NativeUniqueType = 0 });
        world.AddLightMonsterProbe(new MonsterSnapshot { EntityId = 6, PositionX = 10, PositionY = 10, Petrified = true });
        world.AdvanceLightProbes(8); Assert.False(world.LightProbe(4).FullBright);
        Assert.True(world.LightProbe(5).FullBright); Assert.True(world.LightProbe(6).FullBright);
        world.AdvanceLightProbes(9); Assert.True(world.LightProbe(4).FullBright);
    }

    [Fact]
    public void EveryObjectLightingFlagMatchesTheOpenNativeObjectTable()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "assets/txtdata/objects/objdat.tsv"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var rows = File.ReadAllLines(Path.Combine(directory.FullName, "assets/txtdata/objects/objdat.tsv")).Skip(1).ToArray();
        Assert.Equal(109, rows.Length);
        for (uint type = 0; type < rows.Length; type++) {
            var applies = rows[type].Split('\t')[7].Split(',').Contains("Light");
            Assert.Equal(!applies, NativeActorLighting.Object(type).Resolve(10).FullBright);
        }
    }

    [Fact]
    public void ItemsCorpsesObjectsAndMissilesRetainTheirIndependentNativeShadingInOneCell()
    {
        var world = new WorldPresentation(); world.BeginLightTest(Scene()); world.AdvanceLightTest(View());
        world.AddLightProbe(10, default); // DrawItem always uses the tile's light table.
        world.AddLightProbe(11, NativeActorLighting.Corpse(new CorpseSnapshot()));
        world.AddLightProbe(12, NativeActorLighting.Corpse(new CorpseSnapshot { NativeUniqueType = 0 }));
        world.AddLightProbe(13, NativeActorLighting.Object(5)); // Chest uses light; torch bypasses it.
        world.AddLightProbe(14, NativeActorLighting.Object(44));
        world.AddLightProbe(15, NativeActorLighting.Missile(new ProjectileSnapshot { Behavior = (int)AuthoritativeProjectileBehavior.Firebolt }));
        world.AddLightProbe(16, NativeActorLighting.Missile(new ProjectileSnapshot { Behavior = (int)AuthoritativeProjectileBehavior.AcidPuddle }));
        world.AddLightProbe(17, NativeActorLighting.Missile(new ProjectileSnapshot { Behavior = (int)AuthoritativeProjectileBehavior.AcidPuddle }, uniqueSource: true));
        world.AdvanceLightProbes(10);
        foreach (var id in new uint[] { 10,11,13,16 }) Assert.False(world.LightProbe(id).FullBright);
        foreach (var id in new uint[] { 12,14,15,17 }) Assert.True(world.LightProbe(id).FullBright);
        world.AdvanceLightProbes(15);
        foreach (var id in new uint[] { 11,12,13,14 }) Assert.False(world.LightProbe(id).Visible);
        Assert.True(world.LightProbe(10).Visible); Assert.True(world.LightProbe(15).Visible);
        world.RebindLightProbe(15, 16); world.AdvanceLightProbes(10);
        Assert.False(world.LightProbe(15).FullBright); // Reusing a canvas must not retain a previous actor's unlit flag.
    }

    [Fact]
    public void ShatterIsAnUnlitForegroundMissileUntilItSettlesAsAStoneCorpse()
    {
        var corpse = new CorpseSnapshot { NativeStoneShatter = true, NativeShatter = new() { Frame = 1 } };
        Assert.Equal(NativeSceneActorPhase.Missile, NativeSceneDrawOrder.Corpse(corpse));
        var active = NativeActorLighting.Corpse(corpse).Resolve(15);
        Assert.True(active.FullBright && active.Visible);

        corpse.NativeShatter = null;
        Assert.Equal(NativeSceneActorPhase.Corpse, NativeSceneDrawOrder.Corpse(corpse));
        Assert.False(NativeActorLighting.Corpse(corpse).Resolve(15).Visible);
    }

    [Fact]
    public void RealItemAndMissileCommandsUseTheInheritedShaderExactlyOnceWithNativeKindRules()
    {
        var scene = Scene(); scene.Monsters.Add(new MonsterSnapshot { EntityId = 90, NativeUniqueType = 0 });
        var world = new WorldPresentation(); world.BeginLightTest(scene); world.AdvanceLightTest(View());
        world.AddLightItemProbe(new WorldItemSnapshot { EntityId = 20, PositionX = 10, PositionY = 10 });
        world.AddLightMissileProbe(new ProjectileSnapshot { EntityId = 21, PositionX = 10, PositionY = 10, NativeMissileId = "Firebolt" });
        world.AddLightMissileProbe(new ProjectileSnapshot { EntityId = 22, PositionX = 10, PositionY = 10, NativeMissileId = "AcidPuddle" });
        world.AddLightMissileProbe(new ProjectileSnapshot { EntityId = 23, PositionX = 10, PositionY = 10, NativeMissileId = "AcidPuddle", SourceEntityId = 90 });
        world.AdvanceLightProbes(10);
        Assert.False(world.LightProbe(20).FullBright); Assert.False(world.LightProbe(22).FullBright);
        Assert.True(world.LightProbe(21).FullBright); Assert.True(world.LightProbe(23).FullBright);
        foreach (var id in new uint[] { 20, 21, 22, 23 }) {
            Assert.Equal(0, world.LightProbe(id).Bias); Assert.Equal(1, world.LightProbe(id).Draws);
        }
        // Textures keep white modulation: the retained actor shader owns the sole light-table multiplication.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))) directory = directory.Parent;
        foreach (var file in new[] { "WorldPresentation.NativeItems.cs", "WorldPresentation.NativeMissiles.cs" }) {
            var source = File.ReadAllText(Path.Combine(directory!.FullName, "godot-client/Devilution.Client", file));
            Assert.Contains("new Rect2(f.X, f.Y, f.Width, f.Height));", source);
            Assert.DoesNotContain("ShadeChannel", source); Assert.DoesNotContain("Modulate", source);
        }
    }

    [Fact]
    public void WarmPerActorBindingAndDrawsAllocateNothingAndAvoidRepeatedUniformWrites()
    {
        var world = new WorldPresentation(); var scene = Scene(); world.BeginLightTest(scene); world.AdvanceLightTest(View());
        world.AddLightPlayerProbe(scene.Players[0]);
        world.AddLightPlayerProbe(new PlayerSnapshot { EntityId = 2, PositionX = 10, PositionY = 10 });
        world.AddLightProbe(3, default);
        Action<int> frame = i => world.AdvanceLightProbes((byte)(i % 16));
        HotPathAllocation.Warm(frame); var uniforms = world.LightProbe(1).Uniforms;
        Assert.Equal(0, HotPathAllocation.Measure(frame, 1024).Bytes);
        Assert.Equal(uniforms, world.LightProbe(1).Uniforms);
    }

    private static Snapshot Scene() => new() { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 10, PositionY = 10 } } };
    private static NativeSceneViewport View() => NativeSceneViewport.Create(808, 520, 48, 48, 15, 15);
}
