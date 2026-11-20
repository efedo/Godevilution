using Devilution.Client.Acceptance;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class PresentationCaptureEvidenceTests
{
    [Fact]
    public void CountsPlaybackProgressAndIgnoresAnUnchangedPosition()
    {
        var playback = new PresentationCaptureEvidence.Playback();
        playback.Observe(true, 0);
        playback.Observe(true, 0.02);
        playback.Observe(true, 0.02);
        playback.Observe(true, 0.04);
        Assert.Equal(2, playback.AdvancingSamples);
    }

    [Fact]
    public void PausedMutedAndRestartedOutputsDoNotLookLikeProgress()
    {
        var playback = new PresentationCaptureEvidence.Playback();
        playback.Observe(true, 10);
        playback.Observe(false, 11);
        playback.Observe(true, 12);
        playback.Observe(true, double.NaN);
        playback.Observe(true, 13);
        playback.Observe(true, 0);
        Assert.Equal(0, playback.AdvancingSamples);
        playback.Observe(true, 0.01);
        Assert.Equal(1, playback.AdvancingSamples);
    }
}
