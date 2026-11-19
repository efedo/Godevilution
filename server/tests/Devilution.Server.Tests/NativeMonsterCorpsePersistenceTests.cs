using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeMonsterCorpsePersistenceTests
{
    [Theory]
    [InlineData(null, false)] [InlineData(0U, false)] [InlineData(0U, true)]
    public void NativeCorpseArtRoundTripsThroughBothCodecsAndAFreshSimulation(uint? unique, bool stone)
    {
        var art = new DiabloCorpseNativeArt(34, unique, 7) { StoneShatter = stone };
        var options = new DiabloSimulationOptions(new StoreCatalog(), DiabloModule.Instance.Rules) {
            Corpses = [new(9, 0, 3, 3, art, stone ? null : new(0, 20, 1, false))],
        };
        var simulation = DiabloSimulationFactory.Instance.Create(options);
        var template = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 0);
        var runtime = simulation.CreateRuntime(template);
        runtime.Write("hero", hero => { hero.EntityId = 7; hero.PositionX = 1; hero.PositionY = 1; });
        var hero = runtime.Read("hero", value => value);
        var saved = simulation.CaptureSnapshot(hero, 0);
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(saved);
        AuthoritativeSnapshotValidator.Validate(wire);
        var corpse = Assert.Single(Snapshot.Parser.ParseFrom(wire.ToByteArray()).Corpses);
        Assert.True(corpse.HasNativeMonsterType && corpse.HasDirection);
        Assert.Equal(stone, corpse.NativeStoneShatter);
        if (stone) Assert.Null(corpse.Animation);
        else Assert.Equal(MonsterGraphic.Death, corpse.Animation!.Graphic);
        Assert.Equal((34U, 7), (corpse.NativeMonsterType, corpse.Direction));
        Assert.Equal(unique.HasValue, corpse.HasNativeUniqueType);
        var withoutArt = wire.Clone();
        withoutArt.Corpses[0].ClearNativeMonsterType(); withoutArt.Corpses[0].ClearNativeUniqueType(); withoutArt.Corpses[0].ClearDirection();
        withoutArt.Corpses[0].NativeStoneShatter = false;
        Assert.Equal(SnapshotStateHasher.Compute(withoutArt), SnapshotStateHasher.Compute(wire));

        var legacyCodec = new AuthoritativeSaveCodec();
        var legacy = legacyCodec.Deserialize(legacyCodec.Serialize(saved));
        Assert.Equal(art, Assert.Single(legacy.Corpses).NativeArt);
        Assert.Null(Assert.Single(legacy.Corpses).Animation);
        var fresh = DiabloSimulationFactory.Instance.Create(Options(null));
        var restored = template.CreatePlayer(); restored.EntityId = 7;
        fresh.RestoreSnapshot(restored, legacy);
        Assert.Equal(art, Assert.Single(fresh.CaptureSnapshot(restored, 0).Corpses).NativeArt);

        var codec = new DiabloCohortCodec();
        var captured = simulation.CaptureCohortState(runtime);
        var bytes = codec.Serialize(captured);
        var savedCorpse = JsonNode.Parse(bytes)!["Corpses"]![0]!.AsObject();
        Assert.False(savedCorpse.ContainsKey("Animation"));
        Assert.Equal(stone, savedCorpse["NativeArt"]!.AsObject().ContainsKey("StoneShatter"));
        var decoded = codec.Deserialize(bytes);
        Assert.Equal(bytes, codec.Serialize(decoded));
        var candidate = DiabloSimulationFactory.Instance.CreateCohortCandidate(options, decoded);
        Assert.Equal(art, Assert.Single(candidate.Simulation.WorldState.Corpses.Values).NativeArt);
        Assert.Null(Assert.Single(candidate.Simulation.WorldState.Corpses.Values).DeathPresentation);

        // Pre-2.6e JSON has no art field at all, rather than an explicitly written null.
        var old = JsonNode.Parse(bytes)!;
        foreach (var entry in old["Corpses"]!.AsArray()) entry!.AsObject().Remove("NativeArt");
        var older = codec.Deserialize(old.ToJsonString());
        var oldCandidate = DiabloSimulationFactory.Instance.CreateCohortCandidate(Options(null), older);
        Assert.Null(Assert.Single(oldCandidate.Simulation.WorldState.Corpses.Values).NativeArt);
        var oldLegacy = legacyCodec.Deserialize(legacyCodec.Serialize(saved with {
            Corpses = saved.Corpses.Select(value => value with { NativeArt = null, Animation = null }).ToArray(),
        }));
        Assert.Null(Assert.Single(oldLegacy.Corpses).NativeArt);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ActualNativeDefeatRetainsItsTypeAndFacingOnTheImmediatelyAvailableCorpse(bool stone)
    {
        var fixture = new NativeMonsterAnimationFixture(level: 1);
        fixture.Target.RestoreHitPointsQ6(1, 6400);
        fixture.Target.IsPetrified = stone;
        for (ulong tick = 1; fixture.Target.HitPointsQ6 > 0 && tick <= 64; tick++)
            _ = fixture.Simulation.Execute(fixture.Player, new DiabloAttackIntent(fixture.Target.EntityId), tick, [fixture.Player]);
        Assert.Equal(0, fixture.Target.HitPointsQ6);
        Assert.DoesNotContain(fixture.Target.EntityId, fixture.Simulation.WorldState.CombatTargets.Keys);
        var corpse = Assert.Single(fixture.Capture(64).Corpses);
        Assert.NotNull(corpse.NativeArt);
        Assert.Equal(0U, corpse.NativeArt.MonsterType);
        Assert.Equal(stone, corpse.NativeArt.StoneShatter);
        if (stone) Assert.Null(corpse.Animation);
        Assert.Null(corpse.NativeArt.UniqueType);
        Assert.Equal(1, corpse.NativeArt.Direction); // Native SouthWest: killer at (40,41), monster at (40,40).
        Assert.Equal(3, fixture.Target.Direction); // Presentation cannot rewrite gameplay facing or hashes.
    }

    [Theory]
    [InlineData("type")] [InlineData("unique")] [InlineData("direction")] [InlineData("missing-direction")] [InlineData("stone-without-type")] [InlineData("stone-with-death-cursor")]
    public void CorruptCorpseArtIsRefusedByHostAndLegacyImport(string defect)
    {
        var simulation = DiabloSimulationFactory.Instance.Create(Options(new(34, null, 0)));
        var hero = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 0).CreatePlayer(); hero.EntityId = 7;
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CaptureSnapshot(hero, 0));
        var corpse = wire.Corpses[0];
        switch (defect) {
        case "type": corpse.NativeMonsterType = 138; break;
        case "unique": corpse.NativeUniqueType = 100; break;
        case "direction": corpse.Direction = 8; break;
        case "missing-direction": corpse.ClearDirection(); break;
        case "stone-without-type": corpse.ClearDirection(); corpse.ClearNativeMonsterType(); corpse.NativeStoneShatter = true; break;
        case "stone-with-death-cursor": corpse.NativeStoneShatter = true;
            corpse.Animation = new() { Graphic = MonsterGraphic.Death, FrameCount = 2, TicksPerFrame = 1 }; break;
        }
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(wire));
        wire.StateSha256 = "";
        Assert.Throws<InvalidDataException>(() => DiabloProtocolMapper.FromProtocolSnapshot(wire));
    }

    [Fact]
    public void RealStoneCurseAndLethalAttackPresentElevenShatterTicksBeforeStoneCorpse()
    {
        var fixture = new NativeMonsterAnimationFixture(level: 1);
        var simulation = fixture.Simulation;
        var target = fixture.Target;
        var hero = DiabloPlayerTemplate.CreateDefault(0, 6400, 6400, 1).CreatePlayer();
        hero.EntityId = 7; hero.PositionX = 40; hero.PositionY = 41;
        hero.MemorizedSpells.Add(new(8, 1));
        target.BeginMovement(41, 40);
        Assert.True(simulation.Execute(hero, new DiabloCastIntent(8, target.EntityId, 41, 40), 1, [hero]).Succeeded);
        Assert.True(target.IsPetrified);
        Assert.Contains(simulation.WorldState.Projectiles.Values, value => value.Behavior == AuthoritativeProjectileBehavior.StoneCurse);

        target.RestoreHitPointsQ6(1, 6400);
        ulong tick = 2;
        for (; tick <= 64; tick++) {
            _ = simulation.Execute(hero, new DiabloAttackIntent(target.EntityId), tick, [hero]);
            _ = simulation.AdvanceTick(tick, [hero]);
            if (target.HitPointsQ6 == 0) break;
        }
        Assert.DoesNotContain(target.EntityId, simulation.WorldState.CombatTargets.Keys);
        Assert.Equal(0, target.HitPointsQ6);

        for (uint frame = 1; frame <= 11; frame++, tick++) {
            var corpse = Capture(tick);
            Assert.True(corpse.NativeStoneShatter);
            var cursor = Assert.IsType<StoneShatterSnapshot>(corpse.NativeShatter);
            Assert.Equal((frame, 41, 40), (cursor.Frame, cursor.PositionX, cursor.PositionY));
            Assert.Equal((40, 40), (corpse.PositionX, corpse.PositionY));
            _ = simulation.AdvanceTick(tick + 1, [hero]);
        }
        Assert.True(Capture(tick).NativeStoneShatter);
        Assert.Null(Capture(tick).NativeShatter);
        Assert.DoesNotContain(simulation.WorldState.Projectiles.Values, value => value.Behavior == AuthoritativeProjectileBehavior.StoneCurse);

        CorpseSnapshot Capture(ulong at)
        {
            var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(hero, at));
            AuthoritativeSnapshotValidator.Validate(snapshot);
            var decoded = Snapshot.Parser.ParseFrom(snapshot.ToByteArray());
            var corpse = Assert.Single(decoded.Corpses);
            var oldPeer = decoded.Clone();
            oldPeer.Corpses[0].NativeShatter = null;
            Assert.Equal(SnapshotStateHasher.Compute(oldPeer), SnapshotStateHasher.Compute(decoded));
            return corpse;
        }
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void GeneratedFloorPublishesTheNativePaletteRollWithoutAdvancingGameplay(int depth)
    {
        var fixture = new NativeShrineTestFixture(depth, 0);
        var hero = DiabloPlayerTemplate.CreateDefault(0, 6400, 6400, (uint)depth).CreatePlayer();
        hero.EntityId = 7; hero.PositionX = 40; hero.PositionY = 41;
        var before = fixture.Simulation.CapturePresentationSnapshot(hero, 0);
        var coarse = AuthoritativeCathedralDepthGenerator.Generate(depth, 2588, AuthoritativeCathedralEntry.Main);
        // LoadRndLvlPal runs after Freeupstairs, which does not draw RNG.
        var roll = (uint)new Devilution.Engine.DeterministicLegacyRandom(coarse.FinalRandomState).RandomIntBetween(1, 4);
        var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(before, levelGeometry: fixture.World.CapturePresentationLevelGeometry());
        AuthoritativeSnapshotValidator.Validate(snapshot);
        var wire = Snapshot.Parser.ParseFrom(snapshot.ToByteArray());
        var geometry = Assert.Single(wire.LevelGeometry);
        Assert.True(geometry.HasNativePaletteVariant);
        Assert.Equal(roll, geometry.NativePaletteVariant);
        geometry.ClearNativePaletteVariant();
        Assert.Equal(SnapshotStateHasher.Compute(snapshot), SnapshotStateHasher.Compute(wire));
        Assert.Equal(before.RandomState, fixture.Simulation.CapturePresentationSnapshot(hero, 0).RandomState);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void CommandLogReplaysPetrifiedKillInItsRecordedCheckpointFormat(bool preA3)
    {
        var fixture = new NativeMonsterAnimationFixture(level: 1);
        StoreSimulationExecutor CreateExecutor(AuthoritativeCombatTarget? target = null)
            => new(new StoreCatalog(), 0, startingLife: 6400, startingMana: 6400, startingLevelId: 1,
                startingPositionX: 40, startingPositionY: 41, worldWidth: 112, worldHeight: 112,
                startingCombatTargets: target is null ? [] : [target], startingSpells: fixture.NativeWorld.Spells,
                startingMemorizedSpells: [new(8, 1)], startingCombatRules: new AuthoritativeCombatRules(10, 1, 100),
                simulationFactory: new NativeReplayFixtureFactory());

        const uint hero = 1;
        var session = new string('a', 64);
        var target = fixture.Target;
        target.RestoreHitPointsQ6(1, 6400);
        var module = CreateExecutor(target);
        module.InitializeParticipant(session, new AuthoritativeParticipantSelection(null) { EntityId = hero });
        var commands = new AuthoritativeCommandServer(module);
        var identity = new AuthoritativeCohortIdentity(module.CohortModuleId, module.CohortFormatVersion, "0.2.0",
            new string('b', 64), new string('c', 64), 20, AuthoritativeGameMode.SinglePlayer);
        AuthoritativeCohortDocument Checkpoint(ulong generation) => AuthoritativeTcpServer.ComposeCohortDocument(
            generation, identity, module.CaptureCohortState(), commands.CaptureCohortState(), 2, [new(session, hero)]);
        var directory = Directory.CreateTempSubdirectory("stone-replay-").FullName;
        try {
            using (var log = new HostCommandLog(directory, [], 0)) {
                log.RecordCheckpoint(Checkpoint(1));
                var cast = new Command { ClientSequence = 1, RequestedTick = 1, CastRequested = new() {
                    SpellId = 8, Source = CastSourceKind.MemorizedSpell, TargetEntityId = target.EntityId, TargetX = 40, TargetY = 40,
                } };
                var result = commands.Process(session, cast, 1);
                log.RecordCommand(session, cast, 1, result);
                Assert.Equal(CommandStatus.Accepted, result.Status);
                Assert.True(target.IsPetrified);
                for (ulong tick = 2; tick < 64 && target.HitPointsQ6 > 0; tick++) {
                    var hit = new Command { ClientSequence = tick, RequestedTick = tick, AttackRequested = new() {
                        TargetEntityId = target.EntityId,
                    } };
                    log.RecordCommand(session, hit, tick, commands.Process(session, hit, tick));
                }
                Assert.Equal(0, target.HitPointsQ6);
                commands.AdvanceTo(64);
                var end = Checkpoint(2);
                const string shatter = ",\"StoneShatter\":true";
                Assert.Contains(shatter, end.SerializedModuleState);
                if (preA3) end = end with { SerializedModuleState = end.SerializedModuleState.Replace(shatter, "", StringComparison.Ordinal) };
                log.RecordCheckpoint(end);
            }
            var restored = CreateExecutor();
            var replay = AuthoritativeCommandLogReplay.Run(directory, null, null, restored, restored, new(restored));
            Assert.True(replay.Matches, replay.Message);
            Assert.Contains("\"StoneShatter\":true", restored.CaptureCohortState().SerializedState);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class NativeReplayFixtureFactory : IDiabloCohortSimulationFactory
    {
        private static DiabloSimulationOptions Configure(DiabloSimulationOptions options)
            => new(options.StoreCatalog, options.StoreRules) {
                NativeMonsterMetadataFingerprint = NativeMonsterAnimationFixture.Fingerprint,
                CombatTargets = options.CombatTargets, Spells = options.Spells, CombatRules = options.CombatRules,
                FallbackWidth = options.FallbackWidth, FallbackHeight = options.FallbackHeight,
            };

        public DiabloSimulation Create(DiabloSimulationOptions options)
            => DiabloSimulationFactory.Instance.Create(Configure(options));

        public DiabloCohortCandidate CreateCohortCandidate(DiabloSimulationOptions options, DiabloCohortState state)
            => DiabloSimulationFactory.Instance.CreateCohortCandidate(Configure(options), state);
    }

    private static DiabloSimulationOptions Options(DiabloCorpseNativeArt? art)
        => new(new StoreCatalog(), DiabloModule.Instance.Rules) { Corpses = [new(9, 0, 3, 3, art)] };
}
