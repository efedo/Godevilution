using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterJourneyEvidenceTests
{
    private static NativeMonsterDrawObservation Draw(uint level = 1, uint target = 2) => new(100, target, level, 0, null,
        MonsterGraphic.Stand, 0, 1, false, true, false, "sprites/0.png", true, null);
    [Fact]
    public void RequiresTheActualFightTargetAndEveryFoughtLevelButKeepsTraversedFloorsOptional()
    {
        var evidence = new NativeMonsterJourneyEvidence();
        Assert.False(evidence.Observe(1, 3, 100, [Draw()]));
        Assert.True(evidence.Observe(1, 2, 100, [Draw()]));
        Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 2));
        Assert.True(evidence.Observe(2, 4, 100, [Draw(2, 4)]));
        Assert.Equal(new uint[] { 1, 2 }, evidence.Capture(1, 2).Select(f => f.LevelId));
        Assert.All(evidence.Capture(1, 2), f => { Assert.Equal(1, f.Entities); Assert.Equal(0, f.Fallbacks); Assert.Equal(new uint[] { 0 }, f.NativeTypes); });
        var late = new NativeMonsterJourneyEvidence();
        Assert.True(late.Observe(4, 2, 100, [Draw(4)])); Assert.Single(late.Capture(4, 4));
    }
    [Fact]
    public void AnyVisibleMonsterFallbackFailsEvenIfTheIntendedTargetDrewNatively()
    {
        string[] cases = ["fallback", "type", "atlas"];
        Assert.All(cases, kind => {
            var bad = Draw(target: 3);
            bad = kind switch { "fallback" => bad with { NativeArt = false, GenericFallback = true },
                "type" => bad with { NativeMonsterType = null }, _ => bad with { AtlasPath = null } };
            var error = Assert.Throws<InvalidOperationException>(() => new NativeMonsterJourneyEvidence().Observe(1, 2, 100, [Draw(), bad]));
            Assert.Contains("monster 3", error.Message); Assert.Contains("square", error.Message);
        });
    }
    [Fact]
    public void StaleOffscreenOtherLevelAndCorpseDrawsCannotProveTheFight()
    {
        Assert.False(new NativeMonsterJourneyEvidence().Observe(1, 2, 100, [Draw() with { SnapshotTick = 99 },
            Draw() with { AnchorInsideViewport = false }, Draw(2), Draw() with { Corpse = true, Graphic = MonsterGraphic.Death }]));
    }
    [Fact]
    public void MissingUnspawnedWormArtIsExemptWithoutCountingItsSquareAsANativeDraw()
    {
        uint[] cases = [56U, 57U, 58U, 59U];
        Assert.All(cases, type => {
            var worm = Draw(target: 3) with { NativeMonsterType = type, NativeArt = false, GenericFallback = true, AtlasPath = null };
            var evidence = new NativeMonsterJourneyEvidence();
            Assert.True(evidence.Observe(1, 2, 100, [Draw(), worm]));
            var real = Assert.Single(evidence.Capture(1, 1));
            Assert.Equal(1, real.NativeDraws); Assert.Equal(new uint[] { 0 }, real.NativeTypes); Assert.Empty(real.ExemptedTypes);
            Assert.True(evidence.Observe(1, 3, 100, [worm]));
            var mixed = Assert.Single(evidence.Capture(1, 1));
            Assert.Equal(1, mixed.NativeDraws); Assert.Equal(2, mixed.Entities); Assert.Equal(new[] { type }, mixed.ExemptedTypes);
            var onlyWorm = new NativeMonsterJourneyEvidence();
            Assert.True(onlyWorm.Observe(1, 3, 100, [worm]));
            var exempt = Assert.Single(onlyWorm.Capture(1, 1));
            Assert.Equal(0, exempt.NativeDraws); Assert.Empty(exempt.NativeTypes); Assert.Equal(new[] { type }, exempt.ExemptedTypes);
        });
    }

    [Fact]
    public void ExemptingWormsDoesNotSuppressOtherMissingMonsterArt()
    {
        uint[] cases = [55U, 60U];
        Assert.All(cases, type => {
            var missing = Draw() with { NativeMonsterType = type, NativeArt = false, GenericFallback = true, AtlasPath = null };
            Assert.Throws<InvalidOperationException>(() => new NativeMonsterJourneyEvidence().Observe(1, 2, 100, [missing]));
        });
    }

    private static Snapshot Live(uint level = 1) => new() { Tick = 100,
        Players = { new PlayerSnapshot { EntityId = 1, LevelId = level } },
        Monsters = { new MonsterSnapshot { EntityId = 2, LevelId = level, Alive = true, NativeMonsterType = 0 } } };
    private static Snapshot Killed(Snapshot before)
    {
        var dead = before.Clone(); dead.Tick++; dead.Monsters.Clear();
        dead.Corpses.Add(new CorpseSnapshot { EntityId = 2, LevelId = before.Players[0].LevelId, NativeMonsterType = 0 });
        return dead;
    }

    [Fact]
    public void ContinuousFrameSamplingLatchesASingleActionOrCorpseFallbackBetweenClicks()
    {
        (MonsterGraphic graphic, bool corpse)[] cases = [
            (MonsterGraphic.Attack, false),
            (MonsterGraphic.GotHit, false),
            (MonsterGraphic.Special, false),
            (MonsterGraphic.Death, false),
            (MonsterGraphic.Death, true),
        ];
        Assert.All(cases, row => {
            var (graphic, corpse) = row;
            var evidence = new NativeMonsterJourneyEvidence(); var live = Live();
            Assert.True(evidence.Observe(1, 2, 100, [Draw()])); // The only pre-click query passes.
            evidence.ObserveFrame(live, [Draw()]);
            var bad = Draw() with { SnapshotTick = 101, Graphic = graphic, Corpse = corpse,
                NativeArt = false, GenericFallback = true, AtlasPath = null };
            // No further combat click occurs while attack, recovery, special or death settlement runs.
            evidence.ObserveFrame(corpse ? Killed(live) : live, [bad]);
            evidence.ObserveFrame(live, [Draw()]); // A later successful frame cannot erase the failed one.
            var error = Assert.Throws<InvalidOperationException>(() => evidence.ThrowIfFailed());
            Assert.Contains(graphic.ToString(), error.Message); Assert.Contains("tick 101", error.Message);
            Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 1));
            Assert.Throws<InvalidOperationException>(() => evidence.Observe(1, 2, 100, [Draw()]));
        });
    }

    [Fact]
    public void AKillRequiresANativeDeathCorpseOfTheKilledEntityEvenIfAnotherCorpseWasDrawn()
    {
        var evidence = new NativeMonsterJourneyEvidence(); var live = Live();
        evidence.ObserveFrame(live, [Draw()]);
        var dead = Killed(live);
        evidence.ObserveFrame(dead, []); // The death snapshot can arrive before the next real draw.
        Assert.False(evidence.HasRequiredCorpseDraw(1));
        var error = Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 1));
        Assert.Contains("L1", error.Message); Assert.Contains("no native Death corpse draw", error.Message);
        evidence.ObserveFrame(dead, [Draw(target: 3) with { Corpse = true, Graphic = MonsterGraphic.Death }]);
        Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 1));
        evidence.ObserveFrame(dead, [Draw() with { Corpse = true, Graphic = MonsterGraphic.Death }]);
        Assert.True(evidence.HasRequiredCorpseDraw(1));
        var recorded = Assert.Single(evidence.Capture(1, 1));
        Assert.Equal(1, recorded.Kills); Assert.Equal(2, recorded.NativeCorpseDraws); Assert.Equal(1, recorded.NativeDraws);
    }

    [Fact]
    public void ExplicitJourneyKillProofCannotPassWithoutTheNativeCorpseEvenIfNoDeathSnapshotWasSampled()
    {
        var evidence = new NativeMonsterJourneyEvidence();
        evidence.Observe(1, 2, 100, [Draw()]);
        evidence.RecordKill(1, 2);
        Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 1));
        Assert.False(evidence.Observe(1, 2, 100, [Draw() with { Corpse = true, Graphic = MonsterGraphic.Death }]));
        var recorded = Assert.Single(evidence.Capture(1, 1));
        Assert.Equal(1, recorded.Kills); Assert.Equal(1, recorded.NativeCorpseDraws);
    }

    [Fact]
    public void ContinuousSamplingIgnoresOffLevelOrOffscreenDrawsAndDoesNotCountRetainedCorpsesAsFreshKills()
    {
        var evidence = new NativeMonsterJourneyEvidence(); var live = Live();
        live.Corpses.Add(new CorpseSnapshot { EntityId = 3, LevelId = 1, NativeMonsterType = 0 });
        evidence.ObserveFrame(live, [Draw(), Draw(2) with { GenericFallback = true },
            Draw() with { AnchorInsideViewport = false, GenericFallback = true },
            Draw(target: 3) with { Corpse = true, Graphic = MonsterGraphic.Death }]);
        var recorded = Assert.Single(evidence.Capture(1, 1));
        Assert.Equal(0, recorded.Kills); Assert.Equal(1, recorded.NativeCorpseDraws);
    }

    [Fact]
    public void IncidentalKillsOnTraversedFloorsAlsoRequireTheirNativeCorpse()
    {
        var evidence = new NativeMonsterJourneyEvidence(); var live = Live();
        evidence.ObserveFrame(live, [Draw()]); evidence.ObserveFrame(Killed(live), []);
        evidence.Observe(4, 2, 100, [Draw(4)]);
        var error = Assert.Throws<InvalidOperationException>(() => evidence.Capture(4, 4));
        Assert.Contains("L1", error.Message);
    }

    [Fact]
    public void WormExemptionAlsoAppliesToContinuousDeathEvidence()
    {
        uint[] cases = [56U, 57U, 58U, 59U];
        Assert.All(cases, type => {
            var evidence = new NativeMonsterJourneyEvidence(); var live = Live(); live.Monsters[0].NativeMonsterType = type;
            var worm = Draw() with { NativeMonsterType = type, NativeArt = false, GenericFallback = true, AtlasPath = null };
            evidence.ObserveFrame(live, [worm]);
            Assert.True(evidence.Observe(1, 2, 100, [worm]));
            evidence.RecordKill(1, 2);
            var dead = Killed(live); dead.Corpses[0].NativeMonsterType = type;
            evidence.ObserveFrame(dead, [worm with { Corpse = true, Graphic = MonsterGraphic.Death }]);
            var recorded = Assert.Single(evidence.Capture(1, 1));
            Assert.Equal(0, recorded.Kills); Assert.Equal(0, recorded.NativeCorpseDraws); Assert.Equal(0, recorded.NativeDraws);
        });
    }

    [Fact]
    public void DrawingTheFirstCorpseDoesNotSatisfyTheSecondKillOrItsTargetSpecificWait()
    {
        var evidence = new NativeMonsterJourneyEvidence();
        evidence.Observe(1, 2, 100, [Draw(), Draw(target: 3)]);
        evidence.RecordKill(1, 2);
        evidence.Observe(1, 2, 100, [Draw() with { Corpse = true, Graphic = MonsterGraphic.Death }]);
        Assert.True(evidence.HasRequiredCorpseDraw(1, 2)); Assert.True(evidence.HasRequiredCorpseDraw(1));
        Assert.False(evidence.HasRequiredCorpseDraw(1, 3)); // An unrecorded target cannot pass either.
        evidence.RecordKill(1, 3);
        Assert.False(evidence.HasRequiredCorpseDraw(1, 3)); Assert.False(evidence.HasRequiredCorpseDraw(1));
        Assert.True(evidence.HasRequiredCorpseDraw(1, 2));
        var error = Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 1));
        Assert.Contains("monster 3", error.Message);
        evidence.Observe(1, 3, 100, [Draw(target: 3) with { Corpse = true, Graphic = MonsterGraphic.Death }]);
        Assert.True(evidence.HasRequiredCorpseDraw(1, 3)); Assert.True(evidence.HasRequiredCorpseDraw(1));
        Assert.Equal(2, Assert.Single(evidence.Capture(1, 1)).Kills);
    }

    [Fact]
    public void TargetSpecificWaitUsesItsOwnCorpseWhileCaptureStillRequiresAllOtherKills()
    {
        var evidence = new NativeMonsterJourneyEvidence();
        evidence.Observe(1, 2, 100, [Draw(), Draw(target: 3)]);
        evidence.RecordKill(1, 2); evidence.RecordKill(1, 3);
        evidence.Observe(1, 3, 100, [Draw(target: 3) with { Corpse = true, Graphic = MonsterGraphic.Death }]);
        Assert.True(evidence.HasRequiredCorpseDraw(1, 3)); Assert.False(evidence.HasRequiredCorpseDraw(1, 2));
        Assert.False(evidence.HasRequiredCorpseDraw(1));
        Assert.Contains("monster 2", Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 1)).Message);
    }

    [Fact]
    public void PerEntityCorpseWaitPreservesTheExplicitWormExemption()
    {
        uint[] cases = [56U, 57U, 58U, 59U];
        Assert.All(cases, type => {
            var evidence = new NativeMonsterJourneyEvidence();
            evidence.Observe(1, 2, 100, [Draw() with { NativeMonsterType = type, NativeArt = false, GenericFallback = true, AtlasPath = null }]);
            evidence.RecordKill(1, 2);
            Assert.True(evidence.HasRequiredCorpseDraw(1, 2)); Assert.True(evidence.HasRequiredCorpseDraw(1));
            Assert.Equal(0, Assert.Single(evidence.Capture(1, 1)).Kills);
        });
    }

}
