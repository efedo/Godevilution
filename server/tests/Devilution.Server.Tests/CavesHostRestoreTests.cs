using System.Reflection;
using Devilution.Client.Protocol;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

/** Complete module capture -> codec -> fresh prepared host -> projection -> wire -> client admission. */
public sealed class CavesHostRestoreTests
{
    [Theory] [InlineData(false)] [InlineData(true)] [Trait("Category", "Slow")]
    public void NewCavesAndLegacyL8RunsPublishAndRestoreThroughTheRealHost(bool legacy)
        => Check(() => CavesRunTestFixture.Activate(legacy: legacy, cavesSeed: 1), () => CavesRunTestFixture.Activate(cavesSeed: 1), legacy ? 8U : 12U);

    [Fact(Explicit = true)] [Trait("Category", "Slow")]
    public void StockCompiledProfileDescendsToL12AndRestoresWithoutArchiveAccess()
    {
        var profile = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_CAVES_PROFILE")
            ?? throw new InvalidDataException("Select a compiled private all-class Caves profile.");
        var packs = new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry",
            "native_catacombs_population", "native_caves_population" }.Select(n => ContentPackLoader.LoadManifestDirectory(Path.Combine(profile, n))).ToArray();
        var content = ComposedContent.Compose(new(packs[0].Id, packs[0].Version, packs));
        DiabloContentActivation Activate() => DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap.ActivateNativeTownClass(content, 0, 2588);
        Check(Activate, () => Activate(), 12, requireNova: false);
    }

    internal static void Check(Func<DiabloContentActivation> sourceFactory, Func<DiabloContentActivation> freshFactory, uint maximum, bool requireNova = true)
    {
        var activation = sourceFactory();
        var simulation = activation.Simulation;
        var runtime = simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate("caves-host", 0, null, null, null, 0));
        runtime.Write("caves-host", p => p.EntityId = 0x70000001);
        var player = runtime.Read("caves-host", p => p);
        var commands = (DiabloWorldCommandProcessor)typeof(DiabloSimulation).GetField("worldCommands", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(simulation)!;
        for (uint from = 0; from < maximum; from++) {
            var warp = simulation.WorldState.World!.WarpTargets.Single(w => w.SourceLevelId == from && w.TargetLevelId == from + 1);
            player.CurrentAction = null; player.NativeWalkPath = null; player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0;
            player.PositionX = warp.TriggerX; player.PositionY = warp.TriggerY;
            Assert.True(commands.ExecuteLevelTrigger(player, 0, [player]).Succeeded, $"L{from}->L{from + 1}");
        }
        if (maximum == 12 && requireNova) {
            var chest = simulation.WorldState.Objects.Values.First(o => o.LevelId >= 9
                && simulation.WorldState.NativePopulationForLevel(o.LevelId)!.TryGetNativeChestFacts(o, out var facts) && facts!.Var4 == 2);
            player.CurrentAction = null; player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0; player.LevelId = chest.LevelId;
            var cells = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            var cell = cells.First(d => simulation.WorldState.IsWalkable(chest.LevelId, chest.PositionX + d.Item1, chest.PositionY + d.Item2)
                && !simulation.WorldState.IsOccupied(chest.LevelId, chest.PositionX + d.Item1, chest.PositionY + d.Item2, [player], player.EntityId));
            player.PositionX = chest.PositionX + cell.Item1; player.PositionY = chest.PositionY + cell.Item2;
            Assert.True(commands.Execute(player, new DiabloOperateObjectIntent(chest.EntityId), 0, [player]).Succeeded);
            Assert.Equal(AuthoritativeProjectileBehavior.NovaController, Assert.Single(simulation.WorldState.Projectiles.Values).Behavior);
            Admit(DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(player, 0)));
            var combat = (DiabloCombatCommandProcessor)typeof(DiabloSimulation).GetField("combatCommands", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(simulation)!;
            combat.ProcessTrapNova(Assert.Single(simulation.WorldState.Projectiles.Values));
            Assert.Equal(36, simulation.WorldState.Projectiles.Count);
            var initialFanout = new DiabloCohortCodec();
            Assert.Equal(36, initialFanout.Deserialize(initialFanout.Serialize(simulation.CaptureCohortState(runtime))).Projectiles.Count);
            // Retain native flight progress, not just the unopened chest or the initial fanout.
            foreach (var ball in simulation.WorldState.Projectiles.Values.ToArray())
                combat.ProcessObjectTrapMissile(1, ball, (int)chest.LevelId, [player], []);
            Assert.NotEmpty(simulation.WorldState.Projectiles);
            Assert.All(simulation.WorldState.Projectiles.Values, p => {
                Assert.Equal(1U, p.NativeTrapArrow!.MissileDistance);
                Assert.NotEqual((0, 0), (p.TraveledX, p.TraveledY));
            });
        }
        var before = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(player, 0),
            [simulation.CapturePlayerState(player)], player.PlayerClass?.Flags.HasFlag(DiabloPlayerClassFlags.TrapSense) ?? true,
            simulation.Spells, simulation.SpellBooks, simulation.Items, simulation.WorldState.CapturePresentationLevelGeometry(),
            simulation.WorldState.PublishedWarpTargets, monsterMissiles: simulation.MonsterMissiles);
        if (maximum == 12 && requireNova) {
            var unrelated = before.Clone();
            unrelated.Objects.Single(o => o.EntityId == unrelated.Projectiles[0].SourceEntityId).NativeObjectId = 5;
            Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(unrelated));
            Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: unrelated)));
            var foreignFamily = before.Clone();
            foreignFamily.Objects.Single(o => o.EntityId == foreignFamily.Projectiles[0].SourceEntityId).LevelId = 8;
            foreach (var missile in foreignFamily.Projectiles) missile.LevelId = 8;
            Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(foreignFamily));
            Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: foreignFamily)));
        }
        var expectedHash = SnapshotStateHasher.Compute(before);
        Admit(before);
        var cohort = simulation.CaptureCohortState(runtime);
        var codec = new DiabloCohortCodec();
        if (maximum == 12 && requireNova) {
            var tooMany = cohort with { Projectiles = Enumerable.Range(0, 37)
                .Select(i => cohort.Projectiles[0] with { EntityId = 0xE1000000U + (uint)i }).ToArray() };
            Assert.Throws<InvalidDataException>(() => codec.Serialize(tooMany));
            var badAim = cohort.Projectiles[0] with { TargetX = cohort.Projectiles[0].StartX + 3, TargetY = cohort.Projectiles[0].StartY };
            Assert.Throws<InvalidDataException>(() => badAim.NativeTrapArrow!.ValidateShape(badAim));
        }
        var module = new AuthoritativeModuleCohortState("devilution.diablo", 1, cohort.Tick,
            cohort.Participants.Select(p => new AuthoritativeModuleCohortParticipant(p.SessionId, p.EntityId)).ToArray(), codec.Serialize(cohort));
        var fresh = freshFactory();
        var host = new StoreSimulationExecutor(fresh, (session, classId) => fresh.PlayerLoadouts.CreateTemplate(session, 0, null, null, null, 0));
        using (var prepared = host.PrepareCohortRestore(module)) host.CommitCohortRestore(prepared);
        Assert.Equal(module.SerializedState, host.CaptureCohortState().SerializedState);
        var wire = host.CreateSnapshot("caves-host", player.EntityId, 0);
        Admit(wire);
        Assert.Equal(expectedHash, SnapshotStateHasher.Compute(wire));
        Assert.Equal(player.LevelId, Assert.Single(wire.Players).LevelId);
        Assert.Contains(wire.LevelGeometry, l => l.LevelId == maximum);
        Assert.NotEmpty(wire.Monsters);
        if (maximum == 12) {
            Assert.Contains(wire.Objects, o => o.LevelId == 12 && o.NativeObjectId is 74 or 75);
            var changed = codec.Deserialize(module.SerializedState);
            var invalid = changed with { NativeProgression = changed.NativeProgression! with {
                Entries = changed.NativeProgression!.Entries.Select(e => e.LevelId == 12 ? e with { CatacombsLifeQ6 = null } : e).ToArray(),
            } };
            Assert.Throws<InvalidDataException>(() => invalid.ValidateShape());
        }
    }
    private static void Admit(Snapshot snapshot)
    {
        var decoded = Snapshot.Parser.ParseFrom(snapshot.ToByteArray());
        AuthoritativeSnapshotValidator.Validate(decoded);
        var client = new AuthoritativeClientModel();
        client.Apply(new AuthoritativeClientMessage(Snapshot: decoded));
        Assert.Equal(decoded.Tick, client.Snapshot!.Tick);
        Assert.Equal(decoded.Players.Single().LevelId, client.Snapshot.Players.Single().LevelId);
    }
}
