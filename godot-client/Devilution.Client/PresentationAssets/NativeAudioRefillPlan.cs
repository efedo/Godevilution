namespace Devilution.Client.PresentationAssets;

/** Size the queue in source frames. Godot consumes in driver bursts, even between worker wakes. */
internal readonly record struct NativeAudioRefillPlan(int SampleRate, int TargetFrames)
{
    public const int WakeMilliseconds = 8;
    private const int DummyDriverFrames = 4096; // AudioDriverDummy::buffer_frames
    private const int ServerMixFrames = 512; // AudioServer::init
    private const int ResamplerFrames = 128; // AudioStreamPlaybackResampled::INTERNAL_BUFFER_LEN

    public static int DriverBurstFrames(int mixRate, bool dummy, double latencySeconds)
        => dummy ? DummyDriverFrames
            : Math.Max(ServerMixFrames, (int)Math.Ceiling(mixRate * Math.Clamp(latencySeconds, 0, 1)));

    public static NativeAudioRefillPlan Create(int sampleRate, int mixRate, int burstFrames, bool effect)
    {
        // Cover three callbacks, including one just after a refill and two if the
        // worker is delayed. Round to a resampler block and allow its extra read-ahead.
        var burstBudget = (int)Math.Ceiling(3.0 * burstFrames * sampleRate / mixRate / ResamplerFrames)
            * ResamplerFrames + ResamplerFrames;
        // Shorter for effects because overlapping voices start at the queued tail.
        var timeBudget = sampleRate * (effect ? 100 : 300) / 1000;
        return new(sampleRate, Math.Max(burstBudget, timeBudget));
    }

    // Godot rounds the ring to a power of two and reserves one slot for its cursors.
    public float BufferLength => (TargetFrames + 2) / (float)SampleRate;
    public int FramesToWrite(int buffered) => Math.Max(0, TargetFrames - buffered);
}
