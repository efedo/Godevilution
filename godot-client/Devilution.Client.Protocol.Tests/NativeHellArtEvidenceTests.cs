using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativePlayerArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeHellArtEvidenceTests
{
    [Fact]
    public void RoutableHellHasNoObjectOrHudFallbackExemption()
    {
        uint[] cases = [13U, 14U, 15U, 16U];
        Assert.All(cases, level => {
            Assert.True(Devilution.Protocol.NativeDungeonFamilies.IsAvailable(level));
            Assert.True(NativeDungeonArtScope.Contains(level));
            Assert.True(NativeDungeonArtScope.RequiresCompleteEvidence(level));
            Assert.True(NativeCavesArtEvidence.RequiresCompleteArt(level));
            Assert.True(NativeCavesArtEvidence.MatchesScene(level, "hell"));
            Assert.False(NativeCavesArtEvidence.MatchesScene(level, "caves"));
            foreach (var type in NativeObjectArtDefinitions.Vanilla.Select(v => v.Id)) {
                Assert.Throws<InvalidOperationException>(() => NativeCavesArtEvidence.RequireObject(level, 1, type, false, true, true));
                NativeCavesArtEvidence.RequireObject(level, 1, type, true, false, true);
                NativeCavesArtEvidence.RequireObject(level, 1, type, false, true, false);
            }
            var hash = new string('a', 64);
            Assert.Equal("cathedral", Assert.Single(NativePlayerArtCompiler.ValidateLevelBindings([hash], [new(hash, level, "hell")])).Location);
        });
    }

    [Fact]
    public void EveryHellDrawLayerAndHelperLatchesFallbacksRatherThanIgnoringLaterFloors()
    {
        uint[] cases = [13U, 14U, 15U, 16U];
        Assert.All(cases, level => {
            foreach (var kind in Enum.GetValues<NativeWorldDrawKind>()) {
                var evidence = new NativeWorldDrawEvidence();
                evidence.Record(true, level, kind, true, 1, 2);
                Assert.Equal(1, evidence.Capture().NativeDraws);
                evidence.Record(true, level, kind, false, 1, 3);
                Assert.Throws<InvalidOperationException>(evidence.ThrowIfFailed);
            }
            foreach (var kind in Enum.GetValues<HelperOverlayKind>()) {
                var evidence = new NativeWorldDrawEvidence(); evidence.RecordHelper(true, level, kind, 2);
                Assert.Throws<InvalidOperationException>(evidence.ThrowIfFailed);
            }
            var objects = new NativeSpriteJourneyEvidence("object");
            objects.ObserveObjectDraw(2, 1, 27, level, true, false, null);
            Assert.Single(objects.Capture(requireAny: true));
            objects.ObserveObjectDraw(3, 1, 27, level, false, true, "missing hook");
            Assert.Throws<InvalidOperationException>(objects.ThrowIfFailed);
            var worm = new NativeMonsterDrawObservation(2, 1, level, 56, null, Devilution.Protocol.V1.MonsterGraphic.Stand,
                0, 1, false, false, true, null, true, "unexpected Worm");
            Assert.Throws<InvalidOperationException>(() => new NativeMonsterJourneyEvidence().Observe(level, 1, 2, [worm]));
            Assert.True(new NativeMonsterFightCaptureEvidence(level, level).Includes(level));
        });
    }

    [Fact]
    public void HellBindingsCannotLeakOutsideTheirDeclaredDepths()
    {
        var hash = new string('a', 64);
        Assert.Throws<InvalidDataException>(() => NativePlayerArtCompiler.ValidateLevelBindings([hash], [new(hash, 12, "hell")]));
        Assert.False(NativeDungeonArtScope.Contains(17));
    }
}
