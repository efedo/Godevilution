using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterCorpsePresentationTests
{
    private static CorpseSnapshot Corpse() => new() { EntityId = 2, LevelId = 1, NativeMonsterType = 0,
        NativeUniqueType = 0, Direction = 6, PositionX = 1, PositionY = 1,
        Animation = new() { Graphic = MonsterGraphic.Death, Frame = 1, FrameTick = 1, TicksPerFrame = 2, FrameCount = 3 } };

    [Theory]
    [InlineData(99, 1)] [InlineData(100, 1)] [InlineData(100.9, 1)] [InlineData(101, 2)] [InlineData(10000, 2)]
    [InlineData(double.NaN, 1)] [InlineData(double.PositiveInfinity, 1)]
    public void CorpseAdvancesItsPublishedDeathCursorAndClampsWithoutMutatingIt(double tick, int frame)
    {
        var corpse = Corpse(); var original = corpse.ToByteArray();
        Assert.True(NativeMonsterPresentation.TryResolveCorpse(NativeMonsterPresentationTests.Catalog(), corpse,
            NativeMonsterArtFixture.Hash, 1, 100, tick, out var selection, out var diagnostic), diagnostic);
        Assert.Equal((MonsterGraphic.Death, 6, frame), (selection.Graphic, selection.Direction, selection.Frame));
        Assert.Equal(0, selection.Clip.Key.Unique);
        Assert.Equal(original, corpse.ToByteArray());
        corpse.Animation = null;
        Assert.True(NativeMonsterPresentation.TryResolveCorpse(NativeMonsterPresentationTests.Catalog(), corpse,
            NativeMonsterArtFixture.Hash, 1, 101, tick, out var terminal, out diagnostic), diagnostic);
        Assert.Equal((MonsterGraphic.Death, 3), (terminal.Graphic, terminal.Frame)); // The complete source's terminal frame.
    }

    [Theory]
    [InlineData(false, 0U, 1)] [InlineData(true, 0U, 1)] [InlineData(true, 2U, 0)]
    public void CorpseUsesTheSameHeldAndReverseCursorRules(bool reverse, uint ticksPerFrame, int expected)
    {
        var corpse = Corpse(); corpse.Animation.Reverse = reverse; corpse.Animation.TicksPerFrame = ticksPerFrame;
        Assert.True(NativeMonsterPresentation.TryResolveCorpse(NativeMonsterPresentationTests.Catalog(), corpse,
            NativeMonsterArtFixture.Hash, 1, 100, 10000, out var selection, out var diagnostic), diagnostic);
        Assert.Equal((MonsterGraphic.Death, expected), (selection.Graphic, selection.Frame));
    }

    [Theory]
    [InlineData("graphic")] [InlineData("frame")] [InlineData("count")] [InlineData("tick")]
    [InlineData("rate")] [InlineData("source")]
    public void MalformedDeathCursorsCannotSelectStandOrReadOutsideTheSheet(string kind)
    {
        var corpse = Corpse();
        switch (kind) {
        case "graphic": corpse.Animation.Graphic = MonsterGraphic.Stand; break;
        case "frame": corpse.Animation.Frame = corpse.Animation.FrameCount; break;
        case "count": corpse.Animation.FrameCount = 0; break;
        case "tick": corpse.Animation.FrameTick = corpse.Animation.TicksPerFrame; break;
        case "rate": corpse.Animation.TicksPerFrame = 65; break;
        case "source": corpse.Animation.FrameCount = 5; break;
        }
        Assert.False(NativeMonsterPresentation.TryResolveCorpse(NativeMonsterPresentationTests.Catalog(), corpse,
            NativeMonsterArtFixture.Hash, 1, 100, 101, out _, out var diagnostic));
        Assert.NotEmpty(diagnostic);
    }

    [Fact]
    public void RealProtobufAndModelAdmissionReplaceAMonsterWithTheAnimatedCorpseWithoutAnIntermediateStandOrFallback()
    {
        var model = new AuthoritativeClientModel(); var catalog = NativeMonsterPresentationTests.Catalog(); var presentation = new NativeMonsterPresentation();
        var live = new Snapshot { Tick = 100, Players = {
            new PlayerSnapshot { EntityId = 1, LevelId = 1, Life = 6400, LifeMaximum = 6400 },
        }, Monsters = {
            new MonsterSnapshot { EntityId = 2, LevelId = 1, NativeMonsterType = 0, NativeUniqueType = 0, Direction = 6,
                Alive = true, PositionX = 1, PositionY = 1, HitPoints = 100, MaxHitPoints = 100, HitPointsQ6 = 6400, MaxHitPointsQ6 = 6400,
                Animation = new() { Graphic = MonsterGraphic.Attack, Frame = 2, FrameCount = 4, TicksPerFrame = 2 } },
        } };
        model.Apply(new(Snapshot: Snapshot.Parser.ParseFrom(live.ToByteArray())));
        Assert.True(presentation.TryResolve(catalog, model.Snapshot!.Monsters[0], NativeMonsterArtFixture.Hash, 1,
            model.Snapshot.Tick, 100, out var attack, out var diagnostic), diagnostic);
        Assert.Equal(MonsterGraphic.Attack, attack.Graphic);
        var revision = model.AcceptedSnapshotContentRevision;
        var dead = live.Clone(); dead.Tick = 101; dead.Monsters.Clear();
        var corpse = Corpse(); corpse.Animation.Frame = 0; corpse.Animation.FrameTick = 0; corpse.Animation.FrameCount = 4;
        dead.Corpses.Add(corpse);
        model.Apply(new(Snapshot: Snapshot.Parser.ParseFrom(dead.ToByteArray())));
        Assert.True(model.AcceptedSnapshotContentRevision > revision); // Refreshes the retained actor/member command lists.
        Assert.Empty(model.Snapshot!.Monsters);
        var admitted = Assert.Single(model.Snapshot.Corpses);
        Assert.Equal(corpse.Animation, admitted.Animation);
        Assert.True(AuthoritativeCorpsePresentationVisibility.IsVisible(admitted, 1, null, 0, 0, 10));
        var frames = new List<int>();
        foreach (var tick in new double[] { 101, 103, 105, 107, 10000 }) {
            Assert.True(NativeMonsterPresentation.TryResolveCorpse(catalog, admitted, NativeMonsterArtFixture.Hash, 1,
                model.Snapshot.Tick, tick, out var death, out diagnostic), diagnostic);
            Assert.Equal(MonsterGraphic.Death, death.Graphic);
            Assert.Equal(attack.Clip.Key.Type, death.Clip.Key.Type); Assert.Equal(attack.Clip.Key.Unique, death.Clip.Key.Unique);
            Assert.Equal(attack.Direction, death.Direction);
            frames.Add(death.Frame);
        }
        Assert.Equal(new[] { 0, 1, 2, 3, 3 }, frames);
        var terminal = dead.Clone(); terminal.Tick = 109; terminal.Corpses[0].Animation = null;
        model.Apply(new(Snapshot: Snapshot.Parser.ParseFrom(terminal.ToByteArray())));
        Assert.Empty(model.Snapshot!.Monsters);
        Assert.True(NativeMonsterPresentation.TryResolveCorpse(catalog, model.Snapshot.Corpses[0], NativeMonsterArtFixture.Hash, 1,
            model.Snapshot.Tick, 109, out var final, out diagnostic), diagnostic);
        Assert.Equal((MonsterGraphic.Death, 3), (final.Graphic, final.Frame));
        Assert.Equal(2U, live.Monsters[0].Animation.Frame); // Admissions/presentation never mutate earlier evidence.
    }
}
