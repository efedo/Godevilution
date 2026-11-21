using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterFightCaptureEvidenceTests
{
    private static NativeMonsterDrawObservation Draw(uint entity = 2, uint level = 4, MonsterGraphic graphic = MonsterGraphic.Attack,
        bool corpse = false, ulong tick = 100) => new(tick, entity, level, 0, null, graphic, 6, 1, corpse, true, false, "sprites/0.png", true, null);
    private static void Save(NativeMonsterFightCaptureEvidence evidence, NativeMonsterDrawObservation draw)
    {
        var request = evidence.Select([draw]); Assert.NotNull(request); evidence.Saved(request.Value);
    }

    [Fact]
    public void FloorRangeCoversEveryDungeonFloorWithNativeArt()
    {
        (uint first, uint last, bool valid)[] cases = [
            (9U, 12U, true),
            (1U, 12U, true),
            (0U, 4U, false),
            (9U, 13U, true),
            (13U, 16U, true),
            (1U, 16U, true),
            (9U, 17U, false),
            (12U, 9U, false),
        ];
        Assert.All(cases, row => {
            var (first, last, valid) = row;
            if (valid) Assert.True(new NativeMonsterFightCaptureEvidence(first, last).Includes(last));
            else Assert.Throws<ArgumentOutOfRangeException>(() => new NativeMonsterFightCaptureEvidence(first, last));
        });
    }

    [Fact]
    public void SavesOnlyTheClickedVisibleNativeTargetThenItsOwnCorpseAndPrefersAnActionFrame()
    {
        var evidence = new NativeMonsterFightCaptureEvidence(4, 4); evidence.Target(4, 2, 100);
        Assert.Null(evidence.Select([Draw(entity: 3), Draw(level: 3), Draw(tick: 99),
            Draw() with { NativeArt = false }, Draw() with { GenericFallback = true }, Draw() with { AnchorInsideViewport = false },
            Draw() with { NativeMonsterType = null }, Draw() with { AtlasPath = null }]));
        Save(evidence, Draw(graphic: MonsterGraphic.Stand));
        Assert.True(evidence.HasFight(4, 2)); Assert.False(evidence.HasPair(4));
        Save(evidence, Draw(graphic: MonsterGraphic.GotHit, tick: 101)); // Replaces the one-shot-safe initial frame in the same file.
        Assert.Null(evidence.Select([Draw(entity: 3, corpse: true, graphic: MonsterGraphic.Death, tick: 102),
            Draw(corpse: true, graphic: MonsterGraphic.Death, tick: 99), Draw(corpse: true, graphic: MonsterGraphic.Death) with { NativeMonsterType = 1 }]));
        Save(evidence, Draw(corpse: true, graphic: MonsterGraphic.Death, tick: 102));
        var pair = Assert.Single(evidence.Capture());
        Assert.Equal((4U, 2U, 0U), (pair.LevelId, pair.EntityId, pair.NativeMonsterType));
        Assert.Equal(("native-fight-01-L4.png", "GotHit", 101UL), (pair.Fight.File, pair.Fight.Graphic, pair.Fight.SnapshotTick));
        Assert.Equal(("native-fight-02-L4.png", "Death", 102UL), (pair.Corpse.File, pair.Corpse.Graphic, pair.Corpse.SnapshotTick));
        Assert.Null(evidence.Select([Draw()]));
    }

    [Fact]
    public void OneShotTargetsCanUseTheirPreClickNativeFrameAndObservationAloneDoesNotCountAsSaving()
    {
        var evidence = new NativeMonsterFightCaptureEvidence(4, 4); evidence.Target(4, 2, 100);
        Assert.NotNull(evidence.Select([Draw(graphic: MonsterGraphic.Walk)]));
        Assert.False(evidence.HasFight(4, 2)); Assert.Throws<InvalidOperationException>(() => evidence.Capture());
        Save(evidence, Draw(graphic: MonsterGraphic.Walk));
        Save(evidence, Draw(corpse: true, graphic: MonsterGraphic.Death, tick: 101));
        Assert.Equal("Walk", Assert.Single(evidence.Capture()).Fight.Graphic);
    }

    [Fact]
    public void AChangedCombatTargetReplacesAnUnfinishedPairButItsCorpseCannotCompleteTheOldTarget()
    {
        var evidence = new NativeMonsterFightCaptureEvidence(4, 4); evidence.Target(4, 2, 100); Save(evidence, Draw());
        evidence.Target(4, 3, 101); Assert.False(evidence.HasFight(4, 3));
        Save(evidence, Draw(entity: 3, tick: 101));
        Assert.Null(evidence.Select([Draw(corpse: true, graphic: MonsterGraphic.Death, tick: 102)]));
        Save(evidence, Draw(entity: 3, corpse: true, graphic: MonsterGraphic.Death, tick: 102));
        Assert.Equal(3U, Assert.Single(evidence.Capture()).EntityId);
    }

    [Fact]
    public void EveryFoughtLevelNeedsItsOwnPairAndOnlyThoseLevelsAreIncluded()
    {
        var evidence = new NativeMonsterFightCaptureEvidence(4, 5);
        evidence.Target(3, 2, 100); Assert.False(evidence.Includes(3)); Assert.Null(evidence.Select([Draw(level: 3)]));
        evidence.Target(4, 2, 100); Save(evidence, Draw()); Save(evidence, Draw(corpse: true, graphic: MonsterGraphic.Death));
        Assert.Throws<InvalidOperationException>(() => evidence.Capture());
        evidence.Target(5, 3, 100); Save(evidence, Draw(entity: 3, level: 5)); Save(evidence, Draw(entity: 3, level: 5, corpse: true, graphic: MonsterGraphic.Death));
        Assert.Equal(new[] { "native-fight-01-L4.png", "native-fight-03-L5.png" }, evidence.Capture().Select(pair => pair.Fight.File));
    }

    [Fact]
    public void RepeatedClicksDoNotRequireResavingTheSameTargetOrAlterACompletedPair()
    {
        var evidence = new NativeMonsterFightCaptureEvidence(4, 4); evidence.Target(4, 2, 100); Save(evidence, Draw());
        evidence.Target(4, 2, 101); Assert.True(evidence.HasFight(4, 2)); Assert.Null(evidence.Select([Draw(tick: 101)]));
        Save(evidence, Draw(corpse: true, graphic: MonsterGraphic.Death, tick: 102));
        evidence.Target(4, 3, 103); Assert.True(evidence.HasFight(4, 3)); Assert.Equal(2U, Assert.Single(evidence.Capture()).EntityId);
    }
}
