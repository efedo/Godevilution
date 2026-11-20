namespace Devilution.Client.Acceptance;

internal static class PresentationCaptureEvidence
{
    public const string Phase = "PresentationCapture";
    private const double MoviePlaybackSeconds = 0.75;

    internal static bool CanCaptureMovie(bool hasPicture, double audioStart, Playback playback)
        => hasPicture && playback.AdvancingSeconds - audioStart >= MoviePlaybackSeconds;

    internal static bool HasMoviePicture(ReadOnlySpan<byte> rgb)
        => rgb.ContainsAnyExcept((byte)0);

    /** Count progress across consecutive unmuted samples from a real mixer output. */
    internal sealed class Playback
    {
        private double? previous;
        public int AdvancingSamples { get; private set; }
        public double AdvancingSeconds { get; private set; }

        public void Observe(bool audible, double position)
        {
            if (!audible || !double.IsFinite(position) || position < 0) {
                previous = null;
                return;
            }

            if (previous is { } last && position > last) {
                AdvancingSamples++;
                AdvancingSeconds += position - last;
            }
            previous = position;
        }
    }
}
