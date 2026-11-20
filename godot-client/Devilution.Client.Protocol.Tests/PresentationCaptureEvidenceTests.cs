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
    public void MovieCaptureWaitsForItsOwnAudioAndAVisibleFrame()
    {
        var playback = new PresentationCaptureEvidence.Playback();
        playback.Observe(true, 0);
        playback.Observe(true, 1);
        var audioStart = playback.AdvancingSeconds;
        playback.Observe(true, 0); // Next movie starts.
        playback.Observe(true, 0.04);
        playback.Observe(true, 0.08);
        Assert.False(PresentationCaptureEvidence.CanCaptureMovie(true, audioStart, playback));
        playback.Observe(true, 0.8);
        Assert.False(PresentationCaptureEvidence.CanCaptureMovie(false, audioStart, playback));
        Assert.True(PresentationCaptureEvidence.CanCaptureMovie(true, audioStart, playback));

        Assert.False(PresentationCaptureEvidence.HasMoviePicture([0, 0, 0, 0, 0, 0]));
        Assert.True(PresentationCaptureEvidence.HasMoviePicture([0, 0, 0, 0, 0, 1]));
    }

    [Fact]
    public void AReplacementGeneratorDoesNotCreditMovementAcrossTheRestart()
    {
        var playback = new PresentationCaptureEvidence.Playback();
        playback.Observe(true, 0.1, generation: 1);
        playback.Observe(true, 1, generation: 2);
        Assert.Equal(0, playback.AdvancingSeconds);
        playback.Observe(true, 1.25, generation: 2);
        Assert.Equal(0.25, playback.AdvancingSeconds);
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
