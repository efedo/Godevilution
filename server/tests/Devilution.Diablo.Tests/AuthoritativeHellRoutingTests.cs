using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeHellRoutingTests
{
    [Theory] [InlineData(13)] [InlineData(14)] [InlineData(15)] [InlineData(16)]
    public void NativeStairTriggersAndArrivalsComeFromTheL4Minisets(int depth)
    {
        var metadata = HellMetadataTestFixture.RoutingMetadata;
        var depths = new AuthoritativeHellNativeDepths(metadata);
        var warps = depths.CreateWarps(new(new(10, 10), new(30, 30), new(40, 40), new(50, 50)), false);
        var main = AuthoritativeHellGenerator.Generate(depth, depths.Seed, AuthoritativeHellEntry.Main, metadata.SetPieces,
            policy: AuthoritativeHellNativeDepths.RoutingPolicy);
        var geometry = AuthoritativeHellGeometryMaterializer.Materialize((uint)depth, main, metadata, "hell", AuthoritativeHellNativeDepths.RoutingPolicy);
        var enter = warps.Single(w => w.SourceLevelId == depth - 1 && w.TargetLevelId == depth);
        var up = warps.Single(w => w.SourceLevelId == depth && w.TargetLevelId == depth - 1);
        Assert.Equal(main.EntryPosition, new(enter.TargetX, enter.TargetY));
        Assert.Equal((ushort)82, geometry.Level.NativePieceLayer[up.TriggerY * 112 + up.TriggerX]);
        if (depth == 13) {
            Assert.Equal((30, 30), (enter.TriggerX, enter.TriggerY));
            var warpEntry = AuthoritativeHellGenerator.Generate(13, depths.Seed, AuthoritativeHellEntry.TownWarpDown, metadata.SetPieces,
                policy: AuthoritativeHellNativeDepths.RoutingPolicy);
            var town = warps.Single(w => w.SourceLevelId == 0);
            Assert.Equal((41, 80), (town.TriggerX, town.TriggerY));
            Assert.Equal(warpEntry.EntryPosition, new(town.TargetX, town.TargetY));
        }
        if (depth < 16) {
            var down = warps.Single(w => w.SourceLevelId == depth && w.TargetLevelId == depth + 1);
            Assert.Equal((ushort)(depth == 15 ? 369 : 119), geometry.Level.NativePieceLayer[down.TriggerY * 112 + down.TriggerX]);
            var back = warps.Single(w => w.SourceLevelId == depth + 1 && w.TargetLevelId == depth);
            var previous = AuthoritativeHellGenerator.Generate(depth, depths.Seed, AuthoritativeHellEntry.Previous, metadata.SetPieces,
                policy: AuthoritativeHellNativeDepths.RoutingPolicy);
            Assert.Equal(previous.EntryPosition, new(back.TargetX, back.TargetY));
        }
        Assert.DoesNotContain(warps, w => w.TargetLevelId == 17);
        Assert.Equal(10, warps.Count);
    }

    [Theory]
    [InlineData(4U, NativeQuestMode.Full, 0U, 13, 50, 64)]
    [InlineData(5U, NativeQuestMode.Pooled, 13U, 14, 46, 70)]
    [InlineData(7U, NativeQuestMode.Multiplayer, 0U, 13, 82, 72)]
    [InlineData(14U, NativeQuestMode.Pooled, 14U, 15, 84, 48)]
    [InlineData(21U, NativeQuestMode.Multiplayer, 15U, 16, 58, 26)]
    [InlineData(27U, NativeQuestMode.Pooled, 15U, 16, 58, 62)] // The old from-below guard also checked L16's main view.
    public void CampaignAcceptsNativeStairViewsOnSolidSubstitutedFloor(uint seed, NativeQuestMode mode,
        uint source, int depth, int x, int y)
    {
        var metadata = HellMetadataTestFixture.ArrivalRoutingMetadata;
        var multiplayer = mode == NativeQuestMode.Multiplayer;
        var campaign = new AuthoritativeNativeCampaign(seed, mode, multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer) {
            HellQuestSpeech = AuthoritativeHellQuestSpeech.Read(NativeHellCampaignTestFixture.Speech),
            Betrayer = new(5, 4),
        };
        var entry = source == 0 ? AuthoritativeHellEntry.TownWarpDown : AuthoritativeHellEntry.Main;
        var generation = AuthoritativeHellGenerator.GenerateCampaign(depth, campaign.SeedForDepth(depth), entry, metadata.SetPieces,
            null, depth == 15 ? AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs : AuthoritativeHellNativeDepths.RoutingPolicy,
            AuthoritativeHellQuests.HasWarlord(campaign, depth), multiplayer && depth == 15);
        Assert.Equal(new(x, y), generation.EntryPosition);
        var level = AuthoritativeHellGeometryMaterializer.Materialize((uint)depth, generation, metadata, "hell").Level;
        Assert.False(level.IsWalkable(x, y));
        Assert.True(level.IsWalkable(x + 1, y));
        Assert.True(level.IsWalkable(x, y + 1));

        var depths = new AuthoritativeHellNativeDepths(metadata, campaign: campaign);
        var warp = Assert.Single(depths.CreateWarps(default, multiplayer), route => route.SourceLevelId == source && route.TargetLevelId == depth);
        Assert.Equal((x, y), (warp.TargetX, warp.TargetY));
    }

    [Fact]
    public void HellTownWarpUsesNativeEastFirstLandingAndRestoresFromCheckpoint()
    {
        var metadata = HellMetadataTestFixture.ArrivalRoutingMetadata;
        DiabloContentActivation Activate() => NativeHellCampaignTestFixture.Activate(7, NativeQuestMode.Multiplayer,
            gameMode: DiabloGameMode.Multiplayer, hellMetadata: metadata);
        var activation = Activate();
        var (runtime, player) = AuthoritativeCavesRoutingTests.Start(activation, 0);
        player.CharacterLevel = 17;
        AuthoritativeCavesRoutingTests.Use(activation.Simulation, player, 0, 13);
        Assert.Equal((83, 72), (player.PositionX, player.PositionY));
        Assert.False(activation.Simulation.WorldState.IsWalkable(13, 82, 72));
        Assert.True(activation.Simulation.WorldState.IsWalkable(13, 82, 73));
        Assert.Equal(AuthoritativeCatacombsEntry.TownWarpDown,
            Assert.Single(activation.Simulation.WorldState.CaptureNativeFloorEntries()!).DungeonEntry);

        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(activation.Simulation.CaptureCohortState(runtime));
        var restored = Activate().CohortCandidateFactory!(codec.Deserialize(bytes));
        Assert.Equal(bytes, codec.Serialize(restored.Simulation.CaptureCohortState(restored.CreateRuntime())));
    }

    [Fact]
    public void QuestDisabledL15RoutingOpensOnlyThePentagramWithoutChangingNativeDrawsOrTheLiteralOracle()
    {
        var metadata = HellMetadataTestFixture.RoutingMetadata;
        var literal = AuthoritativeHellGenerator.Generate(15, 2588, AuthoritativeHellEntry.Main, metadata.SetPieces);
        var open = AuthoritativeHellGenerator.Generate(15, 2588, AuthoritativeHellEntry.Main, metadata.SetPieces,
            policy: AuthoritativeHellNativeDepths.RoutingPolicy);
        var nativeOpen = AuthoritativeHellGenerator.GenerateFixture(15, 2588, AuthoritativeHellEntry.Main, metadata.SetPieces, gateOpen: true);
        Assert.Equal(literal.RandomDrawCount, open.RandomDrawCount);
        Assert.Equal(literal.FinalRandomState, open.FinalRandomState);
        Assert.Equal(literal.StairsDown, open.StairsDown);
        Assert.Equal(literal.ReplacementMegaTiles, open.ReplacementMegaTiles);
        Assert.Equal(nativeOpen.MegaTiles, open.MegaTiles);
        Assert.Contains((ushort)102, literal.MegaTiles); Assert.DoesNotContain((ushort)111, literal.MegaTiles);
        Assert.Contains((ushort)111, open.MegaTiles); Assert.DoesNotContain((ushort)102, open.MegaTiles);
        Assert.Single(AuthoritativeHellGeometryMaterializer.Materialize(15, literal, metadata, "literal").Triggers);
        Assert.Equal(2, AuthoritativeHellGeometryMaterializer.Materialize(15, open, metadata, "open", AuthoritativeHellNativeDepths.RoutingPolicy).Triggers.Count);
    }

    [Theory] [InlineData(0U)] [InlineData(1U)] [InlineData(2U)] [Trait("Category", "Slow")]
    public void EveryClassDescendsToL16ResumesOnEveryHellFloorAndReturnsByTheHellTownWarp(uint classId)
    {
        var activation = HellRoutingTestFixture.Activate(classId);
        var (runtime, player) = AuthoritativeCavesRoutingTests.Start(activation, classId);
        var simulation = activation.Simulation;
        Assert.False(simulation.WorldState.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Hell));
        Assert.DoesNotContain(simulation.WorldState.PublishedWarpTargets!, w => w.SourceLevelId == 0 && w.TargetLevelId == 13);
        for (uint level = 0; level < 16; level++) {
            AuthoritativeCavesRoutingTests.Use(simulation, player, level, level + 1);
            if (player.LevelId < 13) continue;
            (simulation, runtime, player) = Restore(simulation, runtime, classId);
            Assert.Equal(level + 1, player.LevelId);
            Assert.NotNull(simulation.WorldState.NativePopulationForLevel(player.LevelId));
        }
        for (uint level = 16; level > 12; level--) AuthoritativeCavesRoutingTests.Use(simulation, player, level, level - 1);
        AuthoritativeCavesRoutingTests.Use(simulation, player, 12, 13);
        AuthoritativeCavesRoutingTests.Use(simulation, player, 13, 0);
        Assert.Equal((41, 81), (player.PositionX, player.PositionY));
        Assert.True(simulation.WorldState.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Hell));
        (simulation, runtime, player) = Restore(simulation, runtime, classId);
        Assert.True(simulation.WorldState.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Hell));
        Assert.Contains(simulation.WorldState.PublishedWarpTargets!, w => w.SourceLevelId == 0 && w.TargetLevelId == 13);
        AuthoritativeCavesRoutingTests.Use(simulation, player, 0, 13);
        Assert.Equal(1U, player.CharacterLevel); // Native single-player has no shortcut clvl gate.
        AuthoritativeCavesRoutingTests.Use(simulation, player, 13, 0);
        Restore(simulation, runtime, classId);
    }

    [Theory] [InlineData(16U, false)] [InlineData(17U, true)] [Trait("Category", "Slow")]
    public void MultiplayerHellShortcutUsesTheNativeLevel17GateAndSouthRefusal(uint level, bool allowed)
    {
        var activation = HellRoutingTestFixture.Activate(mode: DiabloGameMode.Multiplayer);
        var (runtime, player) = AuthoritativeCavesRoutingTests.Start(activation, 0);
        player.CharacterLevel = level;
        var warp = activation.Simulation.WorldState.PublishedWarpTargets!.Single(w => w.SourceLevelId == 0 && w.TargetLevelId == 13);
        Assert.Equal(17U, warp.RequiredCharacterLevel);
        player.PositionX = warp.TriggerX; player.PositionY = warp.TriggerY;
        var result = AuthoritativeCavesRoutingTests.Commands(activation.Simulation).ExecuteLevelTrigger(player, 0, [player]);
        Assert.Equal(allowed, result.Succeeded);
        if (!allowed) {
            Assert.Equal(DiabloRuleFailure.NotAllowed, result.Failure);
            Assert.Equal(0U, player.LevelId); Assert.Empty(activation.Simulation.WorldState.CaptureNativeFloorEntries()!);
            Assert.Equal((0, 1), AuthoritativeNativePlayerPathfinder.GetDisplacement(Assert.Single(player.NativeWalkPath!.Directions)));
        } else {
            Assert.Equal(AuthoritativeCatacombsEntry.TownWarpDown, Assert.Single(activation.Simulation.WorldState.CaptureNativeFloorEntries()!).DungeonEntry);
            var (cold, resumed, joined) = Restore(activation.Simulation, runtime, 0);
            AuthoritativeCavesRoutingTests.Use(cold, joined, 13, 12);
            Assert.Equal(AuthoritativeCatacombsEntry.Previous, cold.WorldState.CaptureNativeFloorEntries()!.Single(e => e.LevelId == 12).DungeonEntry);
            Restore(cold, resumed, 0);
        }
    }

    [Theory] [InlineData(false, 8U)] [InlineData(true, 12U)] [Trait("Category", "Slow")]
    public void OlderL8AndL12RunsKeepTheirExactBytesAndCanonicalHash(bool caves, uint depth)
    {
        var old = HellRoutingTestFixture.Activate(enableHell: false, enableCaves: caves);
        var (runtime, player) = AuthoritativeCavesRoutingTests.Start(old, 0);
        for (uint level = 0; level < depth; level++) AuthoritativeCavesRoutingTests.Use(old.Simulation, player, level, level + 1);
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(old.Simulation.CaptureCohortState(runtime));
        var fresh = HellRoutingTestFixture.Activate();
        Assert.Contains(fresh.Simulation.WorldState.World!.WarpTargets, w => w.SourceLevelId == 12 && w.TargetLevelId == 13);
        var candidate = fresh.CohortCandidateFactory!(codec.Deserialize(bytes));
        Assert.Equal(bytes, codec.Serialize(candidate.Simulation.CaptureCohortState(candidate.CreateRuntime())));
        Assert.DoesNotContain(candidate.Simulation.WorldState.World!.WarpTargets, w => w.TargetLevelId > depth);
    }

    [Fact] [Trait("Category", "Slow")]
    public void AConsumedBlockedDirectionNearL12StairsNeedsAFreshWalkOntoTheExactTrigger()
    {
        var activation = HellRoutingTestFixture.Activate();
        var (runtime, player) = AuthoritativeCavesRoutingTests.Start(activation, 0);
        var simulation = activation.Simulation;
        for (uint level = 0; level < 12; level++) AuthoritativeCavesRoutingTests.Use(simulation, player, level, level + 1);
        var exit = simulation.WorldState.World!.WarpTargets.Single(row => row.SourceLevelId == 12 && row.TargetLevelId == 13);
        var commands = AuthoritativeCavesRoutingTests.Commands(simulation);
        var adjacent = new[] { (X: 0, Y: 1), (X: 1, Y: 0), (X: 0, Y: -1), (X: -1, Y: 0) }
            .Select(delta => (X: exit.TriggerX + delta.X, Y: exit.TriggerY + delta.Y))
            .First(cell => simulation.WorldState.IsWalkable(12, cell.X, cell.Y));
        player.CurrentAction = null; player.NativeWalkPath = null; player.CombatMode = DiabloPlayerCombatMode.Stand;
        player.PositionX = adjacent.X; player.PositionY = adjacent.Y;
        Assert.False(commands.ExecuteLevelTrigger(player, 1, [player]).Succeeded);
        Assert.Equal(12U, player.LevelId); // Native triggers.cpp CheckTriggers compares exact tiles, not adjacency.
        var walk = new DiabloMoveToIntent(exit.TriggerX, exit.TriggerY, FollowPath: true);
        Assert.True(simulation.Execute(player, walk, 1, [player]).Succeeded);
        runtime.Write("stair-blocker", p => {
            p.EntityId = 0x70000002; p.LevelId = 12; p.PositionX = exit.TriggerX; p.PositionY = exit.TriggerY;
        });
        var blocker = runtime.Read("stair-blocker", p => p);
        simulation.AdvanceTick(2, [player, blocker]);
        // Native CheckNewPath shifts the direction even when StartWalk/PlrDirOK refuses its occupied tile.
        Assert.Null(player.NativeWalkPath); Assert.Null(player.CurrentAction);
        Assert.Equal((adjacent.X, adjacent.Y, 12U), (player.PositionX, player.PositionY, player.LevelId));
        Assert.True(simulation.Execute(player, walk, 3, [player]).Succeeded);
        for (ulong tick = 4; tick < 40 && player.LevelId == 12; tick++) simulation.AdvanceTick(tick, [player]);
        Assert.Equal(13U, player.LevelId);
    }

    private static (DiabloSimulation, AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent>, AuthoritativePlayerState) Restore(
        DiabloSimulation simulation, AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime, uint classId)
    {
        var codec = new DiabloCohortCodec(); var saved = simulation.CaptureCohortState(runtime); saved.ValidateShape();
        var bytes = codec.Serialize(saved);
        var candidate = HellRoutingTestFixture.Activate(classId, saved.Configuration.GameMode).CohortCandidateFactory!(codec.Deserialize(bytes));
        var restored = candidate.CreateRuntime();
        Assert.Equal(bytes, codec.Serialize(candidate.Simulation.CaptureCohortState(restored)));
        return (candidate.Simulation, restored, restored.Read("caves", p => p));
    }
}
