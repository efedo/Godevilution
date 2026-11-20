namespace Devilution.Client.Acceptance;

internal static class PresentationCaptureEvidence
{
    public const string Phase = "PresentationCapture";

    /** Count progress across consecutive unmuted samples from a real mixer output. */
    internal sealed class Playback
    {
        private double? previous;
        public int AdvancingSamples { get; private set; }

        public void Observe(bool audible, double position)
        {
            if (!audible || !double.IsFinite(position) || position < 0) {
                previous = null;
                return;
            }

            if (previous is { } last && position > last)
                AdvancingSamples++;
            previous = position;
        }
    }
}
