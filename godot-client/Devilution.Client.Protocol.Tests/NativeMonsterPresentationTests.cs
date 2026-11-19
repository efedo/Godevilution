using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterPresentationTests
{
    internal static NativeMonsterCatalogData Data()
    {
        var frames = Enumerable.Range(0, 8).SelectMany(d => Enumerable.Range(0, 4)
            .Select(f => new NativeMonsterFrameRegion(d, f, f * 128, d * 3, 128, 3, -64, -2))).ToArray();
        var data = new NativeMonsterCatalogData(1, "", [new(NativeMonsterArtFixture.Hash, 1, "cathedral")],
            [new("monsters/monstdat.tsv", new string('b', 64)), new("monsters/unique_monstdat.tsv", new string('c', 64))],
            [new(0, "sprites/0.png", 512, 24, new string('d', 64))],
            Enumerable.Range(1, 6).SelectMany(g => new int?[] { null, 0 }.Select(u => new NativeMonsterClipData(0, u, "cathedral", g, 128, 4, 2, 0, frames))).ToArray(), []);
        return data with { PackId = NativeMonsterCatalogFormat.PackId(data) };
    }
    internal static NativeMonsterCatalog Catalog(NativeMonsterCatalogData? data = null)
    {
        Assert.True(NativeMonsterCatalog.TryParse(JsonSerializer.Serialize(data ?? Data(), NativeMonsterCatalogFormat.Json), out var catalog, out var errors), string.Join(" ", errors));
        return catalog!;
    }
    private static MonsterSnapshot Monster() => new() { EntityId = 2, LevelId = 1, NativeMonsterType = 0,
        Direction = 0, PositionX = 1, PositionY = 1, Alive = true, HitPoints = 100, MaxHitPoints = 100,
        HitPointsQ6 = 6400, MaxHitPointsQ6 = 6400 };
    private static NativeMonsterSelection Resolve(NativeMonsterPresentation presentation, MonsterSnapshot state, double tick, ulong snapshot = 100)
    {
        Assert.True(presentation.TryResolve(Catalog(), state, NativeMonsterArtFixture.Hash, 1, snapshot, tick, out var selection, out var diagnostic), diagnostic);
        return selection;
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void StandingUsesEveryDirectionAndCyclesAtTheMetadataRate(int direction)
    {
        var state = Monster(); state.Direction = direction;
        var presentation = new NativeMonsterPresentation();
        var frames = Enumerable.Range(100, 16).Select(t => Resolve(presentation, state, t)).ToArray();
        Assert.All(frames, f => { Assert.Equal(direction, f.Direction); Assert.Equal(MonsterGraphic.Stand, f.Graphic); });
        Assert.Equal(new[] { 2, 2, 3, 3, 0, 0, 1, 1, 2, 2, 3, 3, 0, 0, 1, 1 }, frames.Select(f => f.Frame));
    }

    [Theory]
    [InlineData(100, 0)] [InlineData(103.9, 0)] [InlineData(104, 1)] [InlineData(108, 2)] [InlineData(112, 3)] [InlineData(116, 3)] [InlineData(10000, 3)]
    public void WalkingUsesTheAuthoritativeStepAndNeverWrapsPastItsEnd(double tick, int frame)
    {
        var state = Monster(); state.Moving = true; state.MovementStartedTick = 100; state.MovementEffectTick = 116;
        var selection = Resolve(new(), state, tick);
        Assert.Equal(MonsterGraphic.Walk, selection.Graphic); Assert.Equal(frame, selection.Frame);
    }

    [Theory]
    [InlineData(MonsterGraphic.Attack)] [InlineData(MonsterGraphic.GotHit)] [InlineData(MonsterGraphic.Special)] [InlineData(MonsterGraphic.Death)]
    public void ServerActionWinsOverMovementAdvancesFractionallyAndClampsAtItsFinalFrame(MonsterGraphic graphic)
    {
        var state = Monster(); state.Moving = true; state.NativeUniqueType = 0;
        state.Animation = new() { Graphic = graphic, Frame = 1, FrameTick = 1, TicksPerFrame = 2, FrameCount = 3 };
        var before = state.ToByteArray(); var presentation = new NativeMonsterPresentation();
        Assert.Equal(1, Resolve(presentation, state, 100.9).Frame);
        Assert.Equal(2, Resolve(presentation, state, 101).Frame);
        var final = Resolve(presentation, state, 10000);
        Assert.Equal(graphic, final.Graphic); Assert.Equal(2, final.Frame); Assert.Equal(0, final.Clip.Key.Unique);
        Assert.Equal(before, state.ToByteArray());
    }

    [Theory]
    [InlineData("Sneak")] [InlineData("Gargoyle")]
    public void ReverseSpecialCountsDownAndFreshAdmissionsPreserveItsCursorWithoutAResetFlash(string ai)
    {
        var state = Monster(); state.NativeAi = ai;
        state.Animation = new() { Graphic = MonsterGraphic.Special, Frame = 3, FrameTick = 1,
            FrameCount = 4, TicksPerFrame = 2, Reverse = true };
        state = MonsterSnapshot.Parser.ParseFrom(state.ToByteArray());
        Assert.True(state.Animation.Reverse);
        var presentation = new NativeMonsterPresentation();
        Assert.Equal(3, Resolve(presentation, state, 100.9).Frame);
        Assert.Equal(2, Resolve(presentation, state, 101).Frame);
        // A snapshot at the next native tick publishes the same cursor the presentation just reached.
        state.Animation.Frame = 2; state.Animation.FrameTick = 0;
        Assert.Equal(2, Resolve(presentation, state, 101, 101).Frame);
        Assert.Equal(2, Resolve(presentation, state, 102.9, 101).Frame);
        Assert.Equal(1, Resolve(presentation, state, 103, 101).Frame);
        state.Animation.Frame = 1;
        Assert.Equal(1, Resolve(presentation, state, 103, 103).Frame);
        Assert.Equal(0, Resolve(presentation, state, 105, 103).Frame);
        Assert.Equal(0, Resolve(presentation, state, 10000, 103).Frame);
    }

    [Theory]
    [InlineData(false, 0U)] [InlineData(true, 0U)] [InlineData(false, 3U)] [InlineData(true, uint.MaxValue)]
    public void DormantGargoyleHoldsItsSpecialFrameUntilTheServerReleasesIt(bool reverse, uint frameTick)
    {
        var state = Monster(); state.NativeAi = "Gargoyle";
        state.Animation = new() { Graphic = MonsterGraphic.Special, Frame = 2, FrameCount = 4,
            TicksPerFrame = 0, FrameTick = frameTick, Reverse = reverse };
        var presentation = new NativeMonsterPresentation();
        foreach (var tick in new double[] { 100, 101, 10000 }) {
            var held = Resolve(presentation, state, tick);
            Assert.Equal((MonsterGraphic.Special, 2), (held.Graphic, held.Frame));
        }
        state.Animation.TicksPerFrame = 2; state.Animation.FrameTick = 0;
        Assert.Equal(2, Resolve(presentation, state, 101, 101).Frame);
        Assert.Equal(reverse ? 1 : 3, Resolve(presentation, state, 103, 101).Frame);
    }

    [Fact]
    public void ForwardSneakSpecialAdvancesWhenTheServerDoesNotSetReverse()
    {
        var state = Monster(); state.NativeAi = "Sneak";
        state.Animation = new() { Graphic = MonsterGraphic.Special, FrameCount = 4, TicksPerFrame = 2 };
        var presentation = new NativeMonsterPresentation();
        Assert.Equal(0, Resolve(presentation, state, 100).Frame);
        Assert.Equal(1, Resolve(presentation, state, 102).Frame);
        Assert.Equal(3, Resolve(presentation, state, 10000).Frame);
    }

    [Fact]
    public void PetrificationKeepsTheLastVisibleFrameAndAProvidedFrozenCursorDoesNotAdvance()
    {
        var state = Monster(); var presentation = new NativeMonsterPresentation();
        var before = Resolve(presentation, state, 102);
        state.Petrified = true;
        Assert.Equal(before, Resolve(presentation, state, 10000));
        state.Animation = new() { Graphic = MonsterGraphic.GotHit, Frame = 2, FrameTick = 1, TicksPerFrame = 2, FrameCount = 4 };
        var frozen = Resolve(presentation, state, 10000);
        Assert.Equal(MonsterGraphic.GotHit, frozen.Graphic); Assert.Equal(2, frozen.Frame);
        state.Petrified = false; Assert.Equal(3, Resolve(presentation, state, 10000).Frame);
        presentation.Reset(); state.Petrified = true; state.Animation = null;
        Assert.Equal((MonsterGraphic.Stand, 0), (Resolve(presentation, state, 10000).Graphic, Resolve(presentation, state, 10000).Frame));
    }

    [Fact]
    public void FreshHostPetrificationUsesStandZeroAndDoesNotAdvanceAnUnrecoverableOldWalk()
    {
        var state = Monster(); state.Petrified = true; state.Moving = true;
        state.MovementStartedTick = 90; state.MovementEffectTick = 106;
        var presentation = new NativeMonsterPresentation();
        var frozen = Resolve(presentation, state, 104);
        Assert.Equal((MonsterGraphic.Stand, 0), (frozen.Graphic, frozen.Frame));
        Assert.Equal(frozen, Resolve(presentation, state, 10000));
        state.Petrified = false;
        Assert.Equal(MonsterGraphic.Walk, Resolve(presentation, state, 104).Graphic);
    }

    [Fact]
    public void InfravisionOverridesUniqueAndStoneTranslationsWithoutChangingTheFrozenFrame()
    {
        var data = Data();
        data = data with {
            SchemaVersion = NativeMonsterCatalogFormat.SchemaVersion,
            SourceHashes = [..data.SourceHashes, new("plrgfx/stone.trn", new string('e', 64))],
            Clips = [..data.Clips, ..data.Clips.Where(clip => clip.NativeUniqueType is null).Select(clip => clip with { Petrified = true })],
        };
        var catalog = Catalog(data with { PackId = NativeMonsterCatalogFormat.PackId(data) });
        var state = Monster();
        state.NativeUniqueType = 0;
        state.Petrified = true;
        var presentation = new NativeMonsterPresentation();
        Assert.True(presentation.TryResolve(catalog, state, NativeMonsterArtFixture.Hash, 1, 100, 100, out var stone, out var diagnostic), diagnostic);
        Assert.True(stone.Clip.Key.Petrified);
        Assert.True(presentation.TryResolve(catalog, state, NativeMonsterArtFixture.Hash, 1, 100, 200, out var infra, out diagnostic, infrared: true), diagnostic);
        Assert.Equal(stone.Frame, infra.Frame);
        Assert.False(infra.Clip.Key.Petrified);
        Assert.Null(infra.Clip.Key.Unique);
        Assert.True(presentation.TryResolve(catalog, state, NativeMonsterArtFixture.Hash, 1, 100, 200, out var restored, out diagnostic), diagnostic);
        Assert.Equal(stone, restored);
        Assert.True(NativeActorLighting.Monster(state, infravision: true, unlit: true).Resolve((byte)1).Infrared);
        Assert.False(NativeActorLighting.Monster(state, infravision: true).Resolve((byte)8).Infrared);
        Assert.True(NativeActorLighting.Monster(state, infravision: true).Resolve((byte)9).Infrared);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void CorpseUsesTheLastDeathFrameWithItsUniqueVariantDirectionAndNativeAnchor(bool unique)
    {
        var corpse = new CorpseSnapshot { EntityId = 3, LevelId = 1, NativeMonsterType = 0, Direction = 7 };
        if (unique) corpse.NativeUniqueType = 0;
        Assert.True(NativeMonsterPresentation.TryResolveCorpse(Catalog(), corpse, NativeMonsterArtFixture.Hash, 1, out var frame, out var diagnostic), diagnostic);
        Assert.Equal((MonsterGraphic.Death, 7, 3), (frame.Graphic, frame.Direction, frame.Frame));
        Assert.Equal(unique ? 0 : (int?)null, frame.Clip.Key.Unique);
        var rect = NativeMonsterPresentation.Place(100, 50, frame);
        var native = NativeScenePlacement.ResolveResidentBounds(100, 50, 128, 128, 3);
        Assert.Equal((native.X, native.Y, native.Width, native.Height), (rect.X, rect.Y, rect.Width, rect.Height));
    }

    [Theory]
    [InlineData("legacy")] [InlineData("type")] [InlineData("unique")] [InlineData("direction")]
    [InlineData("frame")] [InlineData("count")] [InlineData("ticks")] [InlineData("graphic")] [InlineData("missing-graphic")]
    public void MissingOrInvalidInputsRequestTheExistingFallback(string kind)
    {
        var state = Monster(); var data = Data();
        switch (kind) {
        case "legacy": state.ClearNativeMonsterType(); break;
        case "type": state.NativeMonsterType = uint.MaxValue; break;
        case "unique": state.NativeUniqueType = uint.MaxValue; break;
        case "direction": state.Direction = 8; break;
        case "frame": state.Animation = new() { Graphic = MonsterGraphic.Attack, Frame = 4, FrameCount = 4, TicksPerFrame = 1 }; break;
        case "count": state.Animation = new() { Graphic = MonsterGraphic.Attack, FrameCount = 5, TicksPerFrame = 1 }; break;
        case "ticks": state.Animation = new() { Graphic = MonsterGraphic.Attack, FrameCount = 4, TicksPerFrame = 65 }; break;
        case "graphic": state.Animation = new() { Graphic = MonsterGraphic.Unspecified, FrameCount = 4, TicksPerFrame = 1 }; break;
        case "missing-graphic": data = data with { Clips = data.Clips.Where(c => c.Graphic != 1).ToArray() }; data = data with { PackId = NativeMonsterCatalogFormat.PackId(data) }; break;
        }
        Assert.False(new NativeMonsterPresentation().TryResolve(Catalog(data), state, NativeMonsterArtFixture.Hash, 1, 100, 100, out _, out var diagnostic));
        Assert.NotEmpty(diagnostic);
    }

    [Fact]
    public void MissingPacksAndMismatchedBindingsFallBackAndTypeZeroRemainsDistinctFromLegacyAbsence()
    {
        var state = Monster(); var presentation = new NativeMonsterPresentation();
        Assert.False(presentation.TryResolve(null, state, NativeMonsterArtFixture.Hash, 1, 100, 100, out _, out _));
        Assert.False(presentation.TryResolve(Catalog(), state, new string('b', 64), 1, 100, 100, out _, out _));
        Assert.False(presentation.TryResolve(Catalog(), state, NativeMonsterArtFixture.Hash, 2, 100, 100, out _, out _));
        Assert.True(state.HasNativeMonsterType); Assert.Equal(0U, state.NativeMonsterType);
        Assert.False(NativeMonsterPresentation.TryResolveCorpse(Catalog(), new CorpseSnapshot { EntityId = 3, LevelId = 1 }, NativeMonsterArtFixture.Hash, 1, out _, out _));
    }

    [Fact]
    public void ArtFieldsSurviveProtobufAndProductionClientModelAdmission()
    {
        var state = Monster(); state.NativeUniqueType = 0;
        state.Animation = new() { Graphic = MonsterGraphic.Attack, Frame = 2, FrameTick = 1, TicksPerFrame = 2, FrameCount = 4 };
        var snapshot = new Snapshot { Tick = 100, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 1, Life = 6400, LifeMaximum = 6400 } }, Monsters = { state }, Corpses = {
            new CorpseSnapshot { EntityId = 3, LevelId = 1, NativeMonsterType = 0, NativeUniqueType = 0, Direction = 7 },
        } };
        var decoded = Snapshot.Parser.ParseFrom(snapshot.ToByteArray()); var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: decoded));
        Assert.True(model.Snapshot!.Monsters[0].HasNativeMonsterType);
        Assert.Equal(state.Animation, model.Snapshot.Monsters[0].Animation);
        Assert.True(model.Snapshot.Corpses[0].HasNativeUniqueType);
        Assert.Equal(7, model.Snapshot.Corpses[0].Direction);
        var revision = model.AcceptedSnapshotContentRevision;
        var next = decoded.Clone(); next.Tick++; next.Monsters[0].Animation.Frame = 3;
        model.Apply(new(Snapshot: next));
        Assert.True(model.AcceptedSnapshotContentRevision > revision);
        Assert.Equal(3U, model.Snapshot.Monsters[0].Animation.Frame);
        Assert.Equal(2U, decoded.Monsters[0].Animation.Frame);

    }
}
