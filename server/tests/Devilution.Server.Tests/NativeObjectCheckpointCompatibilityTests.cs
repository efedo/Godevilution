using System.Text.Json;
using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeObjectCheckpointCompatibilityTests
{
    [Theory]
    [InlineData("Cathedral", 1, 0, false)]
    [InlineData("Catacombs", 7, 1, true)]
    public async Task Pre25aChestAndTrapCheckpointsRemainOperable(
        string family, int depth, int wallMissile, bool linkAbsentInOldSave)
    {
        var source = CreateFixture();
        var hero = NativeShrineHostPublicationTests.Player(source, depth);
        var codec = new DiabloCohortCodec();
        var initial = source.Simulation.CaptureSnapshot(hero, 0);
        var initialOwners = source.World.CaptureNativeTraps()!;
        var saved = NativeShrineHostPublicationTests.Checkpoint(source, hero, initial, depth) with {
            NativeTraps = linkAbsentInOldSave ? [] : initialOwners,
        };

        var bytes = codec.Serialize(saved);
        var old = codec.Deserialize(bytes);
        Assert.Equal(bytes, codec.Serialize(old));
        Assert.Equal(linkAbsentInOldSave ? 0 : 1, old.NativeTraps!.Count);
        var fresh = CreateFixture(old);
        hero = NativeShrineHostPublicationTests.Player(fresh, depth);
        fresh.Simulation.RestoreSnapshot(hero, initial with { Player = Assert.Single(old.Participants).Player, Objects = old.Objects });
        Assert.Equal(old.CathedralItems!.GenerationFingerprint, fresh.World.CathedralItemGenerationFingerprint);
        var armed = Assert.Single(fresh.World.CaptureNativeTraps()!);
        Assert.Equal(DiabloNativeTrapDisposition.Armed, armed.Disposition);
        Assert.Equal(Assert.Single(initialOwners).Facts, armed.Facts);
        Assert.True(fresh.World.CanOperateNativeObject(fresh.Shrine));
        var opened = fresh.Simulation.Execute(hero, new DiabloOperateObjectIntent(fresh.Shrine.EntityId), 0, [hero]);
        Assert.True(opened.Succeeded, $"{family} wall-trapped chest: {opened.Failure}");
        Assert.True(fresh.Shrine.Activated);
        var runtime = fresh.Simulation.CreateRuntime(DiabloPlayerTemplate.CreateDefault(0, 50, 51, (uint)depth));
        runtime.AddParticipant("hero", hero);
        runtime.AdvanceTo(1);
        var fired = Assert.Single(fresh.World.CaptureNativeTraps()!);
        Assert.Equal(DiabloNativeTrapDisposition.Fired, fired.Disposition);
        Assert.Equal(1UL, fired.FiredTick);
        Assert.False(fresh.Shrine.TrapArmed);
        Assert.Empty(fresh.World.ConsumeReadyNativeTraps([hero]));
        var shot = Assert.Single(fresh.World.Projectiles.Values);
        Assert.Equal(armed.Facts.TrapEntityId, shot.SourceEntityId);

        if (linkAbsentInOldSave) {
            var intrinsic = Assert.Single(fresh.World.Objects.Values, value => value.NativeObjectId is >= 68 and <= 70);
            hero.PositionX = intrinsic.PositionX;
            hero.PositionY = intrinsic.PositionY + 1;
            var result = fresh.Simulation.Execute(hero, new DiabloOperateObjectIntent(intrinsic.EntityId), 1, [hero]);
            Assert.True(result.Succeeded, $"{family} intrinsic chest: {result.Failure}");
            Assert.True(intrinsic.Activated);
            Assert.False(intrinsic.TrapArmed);
            Assert.Contains(fresh.World.Projectiles.Values, value => value.SourceEntityId == intrinsic.EntityId
                && value.NativeTrapArrow is { IntrinsicChest: true });
        }

        var midflight = fresh.Simulation.CaptureSnapshot(hero, 1);
        var encoded = codec.Serialize(NativeShrineHostPublicationTests.Checkpoint(fresh, hero, midflight, depth) with {
            NativeTraps = [fired],
        });
        if (wallMissile == 0) {
            var legacy = JsonNode.Parse(encoded)!;
            legacy["NativeTraps"]![0]!.AsObject().Remove("FiredTick");
            encoded = legacy.ToJsonString();
            using var json = JsonDocument.Parse(encoded);
            var arrow = json.RootElement.GetProperty("Projectiles")[0].GetProperty("NativeTrapArrow");
            Assert.Equal(new[] { "NativeObjectSlot", "MissileDistance", "LastCollisionTargetHash" },
                arrow.EnumerateObject().Select(property => property.Name));
        }
        var decoded = codec.Deserialize(encoded);
        var cold = CreateFixture(decoded);
        var restored = NativeShrineHostPublicationTests.Player(cold, depth);
        var continuation = midflight with {
            Player = Assert.Single(decoded.Participants).Player, Objects = decoded.Objects,
            WorldItems = decoded.WorldItems, Projectiles = decoded.Projectiles,
        };
        cold.Simulation.RestoreSnapshot(restored, continuation);
        restored.LastAppliedTick = Assert.Single(decoded.Participants).LastAppliedTick;
        Assert.Equal(decoded.Projectiles, cold.Simulation.CaptureSnapshot(restored, 1).Projectiles);
        Assert.Equal(codec.Serialize(decoded), codec.Serialize(NativeShrineHostPublicationTests.Checkpoint(cold, restored,
            cold.Simulation.CaptureSnapshot(restored, 1), depth) with { NativeTraps = cold.World.CaptureNativeTraps() }));
        Assert.Throws<InvalidDataException>(() => cold.Simulation.RestoreSnapshot(restored, continuation with {
            Projectiles = decoded.Projectiles.Select((value, index) => index == 0 ? value with { WallLeftX = 1 } : value).ToArray(),
        }));

        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(1,
            tick => DiabloProtocolMapper.ToProtocolSnapshot(fresh.Simulation.CapturePresentationSnapshot(hero, tick),
                spells: fresh.Spells), runtime.AdvanceTo);
        await host.ConnectAsync();
        var firstSnapshot = host.Model.Snapshot!;
        Assert.Equal((uint)depth, Assert.Single(firstSnapshot.Players).LevelId);
        Assert.Contains(firstSnapshot.Projectiles, value => value.SourceEntityId == armed.Facts.TrapEntityId);
        Assert.Equal(21UL, (await host.PollAsync(21)).Tick);
        Assert.Null(host.Server.LastClientFailure);

        NativeShrineTestFixture CreateFixture(DiabloCohortState? checkpoint = null)
            => new(depth, 0,
                restoredItems: checkpoint is null ? null : checkpoint.CathedralItems! with {
                    Levels = checkpoint.CathedralItems!.Levels.Where(value => value.LevelId == (uint)depth).ToArray(),
                },
                restoredTraps: checkpoint?.NativeTraps, chestItemCount: 1, nativeMovement: true,
                linkedChestTrapMissile: wallMissile);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void OldVersion12CathedralAndCatacombsChestsRehydrateInTheProductionCandidate()
    {
        const string session = "legacy-chest-cohort";
        var activation = CavesRunTestFixture.Activate(legacy: true);
        var simulation = activation.Simulation;
        var runtime = simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate(session, 0, null, null, null,
            startingLevelId: 0, startingPositionX: 75, startingPositionY: 68));
        runtime.Write(session, hero => hero.EntityId = 0x70000001);
        var player = runtime.Read(session, hero => hero);
        var world = simulation.WorldState;
        var travel = new DiabloWorldCommandProcessor(world, simulation.PlayerAnimations, true,
            items: simulation.Items, spells: simulation.Spells);
        var codec = new DiabloCohortCodec();
        const string version12Encoding = "{\"FormatVersion\":12}";
        for (uint from = 0; from < 5; from++) {
            var stairs = world.PublishedWarpTargets!.Single(value => value.SourceLevelId == from && value.TargetLevelId == from + 1);
            player.CurrentAction = null;
            player.CombatMode = DiabloPlayerCombatMode.Stand;
            player.CombatModeEndTick = 0;
            player.PositionX = stairs.TriggerX;
            player.PositionY = stairs.TriggerY;
            Assert.True(travel.ExecuteLevelTrigger(player, 0, [player]).Succeeded, $"Legacy chest cohort L{from}->L{from + 1}.");
            if (player.LevelId is 1 or 5)
                RestoreAndOpen(player.LevelId);
        }

        void RestoreAndOpen(uint depth)
        {
            var before = simulation.CaptureCohortState(runtime);
            var bytes = codec.SerializeForReplay(before, version12Encoding);
            using var json = JsonDocument.Parse(bytes);
            Assert.Equal(12, json.RootElement.GetProperty("FormatVersion").GetInt32());
            var decoded = codec.Deserialize(bytes);
            var cold = activation.CohortCandidateFactory!(decoded);
            var resumed = cold.CreateRuntime();
            var restored = resumed.Read(session, hero => hero);
            var owned = cold.Simulation.WorldState;
            var next = cold.Simulation.CaptureCohortState(resumed);
            Assert.Equal(bytes, codec.SerializeForReplay(next, bytes));
            Assert.Equal(decoded.CathedralItems!.GenerationFingerprint, owned.CathedralItemGenerationFingerprint);
            Assert.Equal(depth, restored.LevelId);
            var chest = owned.Objects.Values.First(value => value.LevelId == depth && owned.CanOperateNativeChest(value)
                && (depth == 1 ? value.NativeObjectId is 5 or 6 or 7 : value.NativeObjectId is >= 68 and <= 70 && value.TrapArmed));
            var approach = new[] { (0, 1), (1, 0), (0, -1), (-1, 0) }
                .Select(offset => (X: chest.PositionX + offset.Item1, Y: chest.PositionY + offset.Item2))
                .First(cell => owned.IsWalkable(depth, cell.X, cell.Y)
                    && !owned.IsOccupied(depth, cell.X, cell.Y, [restored], restored.EntityId));
            restored.PositionX = approach.X;
            restored.PositionY = approach.Y;
            restored.CurrentAction = null;
            restored.CombatModeEndTick = 0;
            restored.CombatMode = DiabloPlayerCombatMode.Stand;
            var opened = cold.Simulation.Execute(restored, new DiabloOperateObjectIntent(chest.EntityId), 1, [restored]);
            Assert.True(opened.Succeeded, $"L{depth} version 12 chest {chest.NativeObjectId}: {opened.Failure}");
            Assert.True(chest.Activated);
            if (depth == 5) {
                Assert.False(chest.TrapArmed);
                Assert.Contains(owned.Projectiles.Values, value => value.SourceEntityId == chest.EntityId
                    && value.NativeTrapArrow is { IntrinsicChest: true });
            }
        }
    }
}
