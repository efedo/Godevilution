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
    [Theory]
    [InlineData("fallback")] [InlineData("type")] [InlineData("atlas")]
    public void AnyVisibleMonsterFallbackFailsEvenIfTheIntendedTargetDrewNatively(string kind)
    {
        var bad = Draw(target: 3);
        bad = kind switch { "fallback" => bad with { NativeArt = false, GenericFallback = true },
            "type" => bad with { NativeMonsterType = null }, _ => bad with { AtlasPath = null } };
        var error = Assert.Throws<InvalidOperationException>(() => new NativeMonsterJourneyEvidence().Observe(1, 2, 100, [Draw(), bad]));
        Assert.Contains("monster 3", error.Message); Assert.Contains("square", error.Message);
    }
    [Fact]
    public void StaleOffscreenOtherLevelAndCorpseDrawsCannotProveTheFight()
    {
        Assert.False(new NativeMonsterJourneyEvidence().Observe(1, 2, 100, [Draw() with { SnapshotTick = 99 },
            Draw() with { AnchorInsideViewport = false }, Draw(2), Draw() with { Corpse = true }]));
    }
    [Theory]
    [InlineData(56U)] [InlineData(57U)] [InlineData(58U)] [InlineData(59U)]
    public void MissingUnspawnedWormArtIsExemptWithoutCountingItsSquareAsANativeDraw(uint type)
    {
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
    }

    [Theory]
    [InlineData(55U)] [InlineData(60U)]
    public void ExemptingWormsDoesNotSuppressOtherMissingMonsterArt(uint type)
    {
        var missing = Draw() with { NativeMonsterType = type, NativeArt = false, GenericFallback = true, AtlasPath = null };
        Assert.Throws<InvalidOperationException>(() => new NativeMonsterJourneyEvidence().Observe(1, 2, 100, [missing]));
    }

}
