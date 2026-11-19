namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeMoviePosition(long Loop, int Frame, long TimeInLoop)
{
    public bool SkippedSince(NativeMoviePosition previous)
        => Loop != previous.Loop || Frame - previous.Frame > 1;

    public int AudioFrame(int sampleRate, int length)
        => (int)Math.Min(length, TimeInLoop * sampleRate / NativeMovieClock.UnitsPerSecond);
}

/** storm_svid.cpp uses elapsed monotonic time to advance the video and its associated audio. */
internal sealed class NativeMovieClock(NativeMovieVideo video, bool loop, TimeProvider? time = null)
{
    internal const int UnitsPerSecond = 100000;
    private readonly TimeProvider source = time ?? TimeProvider.System;
    private long start;
    public void Start() => start = source.GetTimestamp();

    // Frame numbers are one-based, like NativeMovieReader.Position.
    public NativeMoviePosition? Position()
    {
        var elapsed = Math.Max(0, source.GetElapsedTime(start).Ticks) / (TimeSpan.TicksPerSecond / UnitsPerSecond);
        var duration = (long)video.FrameTime * video.Frames;
        if (!loop && elapsed >= duration) return null;
        return new(elapsed / duration, (int)(elapsed % duration / video.FrameTime) + 1, elapsed % duration);
    }
}
