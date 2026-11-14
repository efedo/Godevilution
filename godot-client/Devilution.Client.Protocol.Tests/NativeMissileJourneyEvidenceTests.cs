using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMissileJourneyEvidenceTests
{
    [Fact]
    public void OnScreenPublishedMissileCannotPassWithZeroDrawsOrOnlyDrawsOnAnotherLevel()
    {
        var evidence = new NativeSpriteJourneyEvidence("missile");
        Assert.Empty(evidence.Capture()); // A floor with no missiles has no draw requirement.
        evidence.ExpectDraw(5, 100);
        Assert.Contains("No native missile draws were observed on L5", Assert.Throws<InvalidOperationException>(() => evidence.Capture()).Message);
        evidence.Observe([new(100, 101, 4, 0, true, true, null)]);
        Assert.Contains("L5", Assert.Throws<InvalidOperationException>(() => evidence.Capture()).Message);
        evidence.Observe([new(101, 100, 5, 0, true, false, null)]); // Off-screen art cannot satisfy it.
        Assert.Throws<InvalidOperationException>(() => evidence.Capture());
        evidence.Observe([new(102, 100, 5, 0, true, true, null)]);
        Assert.Equal(1, evidence.Capture().Single(row => row.LevelId == 5).NativeDraws);
        Assert.Equal(new uint[] { 5 }, evidence.ExpectedLevels);
    }

    [Fact]
    public void TransientFallbackAfterANativeMissileDrawStillFailsTheJourney()
    {
        var evidence = new NativeSpriteJourneyEvidence("missile"); evidence.ExpectDraw(5, 100);
        evidence.Observe([new(100, 100, 5, 0, true, true, null)]);
        evidence.Observe([new(101, 100, 5, 0, false, true, "missing impact sheet")]);
        Assert.Contains("missing impact sheet", Assert.Throws<InvalidOperationException>(() => evidence.Capture()).Message);
    }

    [Fact]
    public void ContinuousSamplingReusesExpectedAndDrawnEntitySetsWithoutAllocating()
    {
        var evidence = new NativeSpriteJourneyEvidence("missile");
        var rows = new NativeSpriteDrawObservation[] { new(100, 100, 5, 0, true, true, null) };
        void Frame() { evidence.ExpectDraw(5, 100); evidence.Observe(rows); }
        for (var i = 0; i < 1000; i++) Frame();
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) Frame();
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 128);
    }
}
