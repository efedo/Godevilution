using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Protocol.V1;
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

    private static DiabloSimulationOptions Options(DiabloCorpseNativeArt? art)
        => new(new StoreCatalog(), DiabloModule.Instance.Rules) { Corpses = [new(9, 0, 3, 3, art)] };
}
