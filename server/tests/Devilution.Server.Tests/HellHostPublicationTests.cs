using System.Reflection;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

/** Real Hell owners through module capture, host validation/TCP, protobuf, client admission and cold snapshot restore. */
public sealed class HellHostPublicationTests
{
    [Fact] [Trait("Category", "Slow")]
    public void NewHellPopulationDefinitionRestoresAnOlderCavesCohortUnchanged()
        => CavesHostRestoreTests.Check(() => CavesRunTestFixture.Activate(cavesSeed: 1),
            () => HellRunTestFixture.Activate(), 12);

    [Theory] [InlineData(13, 71U)] [InlineData(14, 47U)] [InlineData(15, 259U)] [InlineData(16, 2588U)] [Trait("Category", "Slow")]
    public async Task EveryHellFloorPublishesAndResumesWithItsOwnObjects(int depth, uint seed)
    {
        var fixture = new BoundHell(depth, seed);
        Assert.DoesNotContain(fixture.World.PublishedWarpTargets, w => w.SourceLevelId >= 13 || w.TargetLevelId >= 13);
        if (depth < 16) {
            foreach (var type in new uint[] { 67, 80 }) {
                var value = fixture.World.Objects.Values.First(o => o.NativeObjectId == type);
                Operate(fixture, value);
                Assert.True(value.Activated);
                Assert.False(fixture.Rules.Execute(fixture.Player, new DiabloOperateObjectIntent(value.EntityId), 0, [fixture.Player]).Succeeded);
            }
        }
        await PublishAndRestore(fixture, depth, seed);
    }

    [Theory] [InlineData(13, 0)] [InlineData(13, 1)] [InlineData(13, 2)] [InlineData(14, 2)] [InlineData(15, 2)] [Trait("Category", "Slow")]
    public async Task HellChestMissilesKeepTheirRealOwnerAcrossPublicationAndResume(int depth, int trap)
    {
        var fixture = new BoundHell(depth, 2);
        var chest = fixture.World.Objects.Values.First(o => o.NativeObjectId is >= 68 and <= 70
            && fixture.Build.Owner.TryGetNativeChestFacts(o, out var facts) && facts!.Var4 == trap);
        Operate(fixture, chest);
        Assert.True(chest.Activated); Assert.False(chest.TrapArmed);
        Assert.Single(fixture.World.Projectiles);
        await PublishAndRestore(fixture, depth, 2);
        if (trap == 2) {
            fixture.Combat.ProcessTrapNova(fixture.World.Projectiles.Values.Single());
            Assert.Equal(36, fixture.World.Projectiles.Count);
        }
        // Use the real world tick, including monster controllers and pending missile collisions.
        fixture.Runtime.AdvanceTo(1);
        // A close arrow may already have struck the adjacent opener; the birth restore above retains that pending arrow.
        await PublishAndRestore(fixture, depth, 2);
    }

    private static void Operate(BoundHell fixture, AuthoritativeWorldObject value)
    {
        var cell = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.First(d =>
            fixture.World.IsWalkable(value.LevelId, value.PositionX + d.Item1, value.PositionY + d.Item2)
            && !fixture.World.IsOccupied(value.LevelId, value.PositionX + d.Item1, value.PositionY + d.Item2, [fixture.Player], fixture.Player.EntityId));
        fixture.Player.PositionX = value.PositionX + cell.Item1; fixture.Player.PositionY = value.PositionY + cell.Item2;
        var result = fixture.Rules.Execute(fixture.Player, new DiabloOperateObjectIntent(value.EntityId), 0, [fixture.Player]);
        Assert.True(result.Succeeded, result.Failure.ToString());
    }

    private static Snapshot Wire(BoundHell fixture)
        => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Simulation.CapturePresentationSnapshot(fixture.Player, fixture.Runtime.LastAdvancedTick),
            [fixture.Simulation.CapturePlayerState(fixture.Player)],
            fixture.Player.PlayerClass?.Flags.HasFlag(DiabloPlayerClassFlags.TrapSense) ?? true,
            fixture.Spells, fixture.Simulation.SpellBooks, fixture.Items, fixture.World.CapturePresentationLevelGeometry(),
            fixture.World.PublishedWarpTargets, monsterMissiles: fixture.Simulation.MonsterMissiles);

    private static async Task Publish(BoundHell fixture)
    {
        var wire = Wire(fixture);
        AuthoritativeSnapshotValidator.Validate(wire);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(wire.ToByteArray())));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(fixture.Runtime.LastAdvancedTick, _ => Wire(fixture), _ => { });
        await host.ConnectAsync();
        Assert.Equal(fixture.World.Objects.Count, host.Model.Snapshot!.Objects.Count);
        Assert.Equal(fixture.World.Projectiles.Count, host.Model.Snapshot.Projectiles.Count);
        Assert.Null(host.Server.LastClientFailure);
    }

    private static async Task PublishAndRestore(BoundHell source, int depth, uint seed)
    {
        await Publish(source);
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(source.Simulation.CaptureCohortState(source.Runtime));
        var decoded = codec.Deserialize(bytes);
        Assert.Equal(bytes, codec.Serialize(decoded));
        var activation = HellRunTestFixture.Activate(seed);
        var host = new StoreSimulationExecutor(activation,
            (session, _) => activation.PlayerLoadouts.CreateTemplate(session, 0, null, null, null, 0));
        var module = new AuthoritativeModuleCohortState("devilution.diablo", 1, decoded.Tick,
            decoded.Participants.Select(p => new AuthoritativeModuleCohortParticipant(p.SessionId, p.EntityId)).ToArray(), bytes);
        using (var prepared = host.PrepareCohortRestore(module)) host.CommitCohortRestore(prepared);
        Assert.Equal(bytes, host.CaptureCohortState().SerializedState);
        var wire = host.CreateSnapshot("hell-host", source.Player.EntityId, decoded.Tick);
        AuthoritativeSnapshotValidator.Validate(wire);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(wire.ToByteArray())));
        var expected = Wire(source);
        Assert.Equal(expected.Objects.Count, wire.Objects.Count);
        foreach (var value in expected.Objects) Assert.Equal(value, wire.Objects.Single(o => o.EntityId == value.EntityId));
        Assert.Equal(expected.Projectiles.Count, wire.Projectiles.Count);
        foreach (var value in expected.Projectiles) {
            // Native missile animation/light cursors are transient across resume; the codec deliberately excludes them.
            // All retained flight, impact, damage and owner fields must remain identical.
            var left = value.Clone(); var right = wire.Projectiles.Single(p => p.EntityId == value.EntityId).Clone();
            left.NativeAnimation = null; right.NativeAnimation = null;
            Assert.Equal(left, right);
        }
        await using var publication = new NativeTrapHostPublicationTests.SnapshotHost(decoded.Tick, _ => wire, _ => { });
        await publication.ConnectAsync();
        Assert.Null(publication.Server.LastClientFailure);
        if (decoded.Projectiles.Any(p => p.NativeTrapArrow?.MissileTypeId is 4 or 42)) {
            var forged = wire.Clone();
            forged.Objects.Single(o => o.EntityId == forged.Projectiles[0].SourceEntityId).NativeObjectId = 5;
            Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(forged));
            Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: forged)));
            var overflow = decoded with { Projectiles = Enumerable.Range(0, 37).Select(i =>
                decoded.Projectiles[0] with { EntityId = 0xE1000000U + (uint)i }).ToArray() };
            Assert.Throws<InvalidDataException>(() => codec.Serialize(overflow));
        }
    }

    private sealed class BoundHell
    {
        internal DiabloSimulation Simulation { get; }
        internal DiabloWorldState World => Simulation.WorldState;
        internal AuthoritativeNativeDungeonFloorBuild Build { get; }
        internal AuthoritativePlayerState Player { get; }
        internal Devilution.Engine.AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> Runtime { get; }
        internal DiabloWorldCommandProcessor Rules { get; }
        internal DiabloCombatCommandProcessor Combat { get; }
        internal AuthoritativeSpellCatalog Spells => Simulation.Spells!;
        internal AuthoritativeItemCatalog Items => Simulation.Items!;
        internal BoundHell(int depth, uint seed = 2588)
        {
            var activation = HellRunTestFixture.Activate(seed);
            Simulation = activation.Simulation;
            Build = HellRunTestFixture.Enter(activation, depth);
            Runtime = Simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate("hell-host", 0, null, null, null, 0));
            Runtime.Write("hell-host", p => p.EntityId = 0x70000001);
            Player = Runtime.Read("hell-host", p => p); Player.LevelId = (uint)depth;
            var cell = Enumerable.Range(0, 112 * 112).First(c => World.IsWalkable((uint)depth, c % 112, c / 112)
                && !World.IsOccupied((uint)depth, c % 112, c / 112, [Player], Player.EntityId));
            Player.PositionX = cell % 112; Player.PositionY = cell / 112;
            Rules = (DiabloWorldCommandProcessor)typeof(DiabloSimulation).GetField("worldCommands", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Simulation)!;
            Combat = (DiabloCombatCommandProcessor)typeof(DiabloSimulation).GetField("combatCommands", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Simulation)!;
        }
    }
}
