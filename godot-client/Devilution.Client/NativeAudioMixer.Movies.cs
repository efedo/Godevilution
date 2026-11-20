using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;
using NumericsVector = System.Numerics.Vector2;

namespace Devilution.Client;

internal sealed partial class NativeAudioMixer
{
    private const string MovieBus = "Movies";
    private readonly NativeAudioStreamVoice movie = new();
    private Output movieOutput = null!;
    private int movieBusIndex;
    private NativeMovieClock? movieClock;
    private NativeMoviePosition moviePosition;
    private long movieQueuedFrame, movieFramesPerLoop;
    private long moviePlaybackStart, movieOutputGeneration;

    private void InstallMovieOutput()
    {
        movieBusIndex = EnsureBus(MovieBus);
        movieOutput = CreateOutput("MovieAudio", MovieBus, ReadMovieFrames);
    }

    private void RefreshMovieVolume()
    {
        // storm_svid.cpp GetVolume scales the slider linearly for movies.
        var gain = (float)(Settings.SfxVolume - NativeAudioSettings.MinVolume) / -NativeAudioSettings.MinVolume;
        AudioServer.SetBusVolumeDb(movieBusIndex, Mathf.LinearToDb(Math.Max(0.0001f, gain)));
        AudioServer.SetBusMute(movieBusIndex, EffectsMuted || focusMuted);
    }

    public bool StartMovieStream(NativeWaveReader input, NativeMovieClock clock)
    {
        lock (refillGate) {
            StopMovieStream();
            movie.Replace(input, NumericsVector.One, loop: false);
            movieClock = clock;
            moviePosition = new(0, 1, 0);
            movieQueuedFrame = 0;
            movieFramesPerLoop = clock.AudioFramesPerLoop(movie.SampleRate);
            if (StartMovieOutputLocked()) {
                // Start the video timeline after priming PCM, before returning to the screen.
                clock.Start();
                return true;
            }
            StopMovieStream();
            return false;
        }
    }

    public void StopMovieStream()
    {
        lock (refillGate) {
            movieClock = null;
            movieOutput.Stop();
            movie.Dispose();
        }
    }

    private bool StartMovieOutputLocked()
    {
        moviePlaybackStart = movieQueuedFrame;
        movieOutputGeneration++;
        return StartOutputLocked(movieOutput, movie.SampleRate, "native movie");
    }

    /** Measure only consumed decoder frames in the current generator, excluding padding and seeks. */
    internal (long OutputGeneration, double DecodedSeconds)? ObserveMoviePlayback()
    {
        lock (refillGate) {
            if (movieClock is null || !movieOutput.Active || movieOutput.Failure is not null) return null;

            var playedThrough = Math.Min(movieQueuedFrame, moviePlaybackStart + movieOutput.PlayedFrames);
            var pcmFrames = Math.Min(movieFramesPerLoop, movie.Length);
            long DecodedThrough(long frame)
                => frame / movieFramesPerLoop * pcmFrames + Math.Min(frame % movieFramesPerLoop, pcmFrames);
            var decoded = DecodedThrough(playedThrough) - DecodedThrough(moviePlaybackStart);
            return (movieOutputGeneration, (double)decoded / movie.SampleRate);
        }
    }

    private int ReadMovieFrames(Span<NumericsVector> frames)
    {
        var written = 0;
        while (written < frames.Length && (movieClock!.Loops || movieQueuedFrame < movieFramesPerLoop)) {
            var offset = movieQueuedFrame % movieFramesPerLoop;
            var count = (int)Math.Min(frames.Length - written, movieFramesPerLoop - offset);
            var filled = movie.Read(frames.Slice(written, count));
            // A movie's audio track may run short. Pad to the video period and
            // wrap at that boundary even when no render frames are processed.
            frames.Slice(written + filled, count - filled).Clear();
            written += count;
            movieQueuedFrame += count;
            if (offset + count == movieFramesPerLoop) movie.SeekFrame(0);
        }
        return written;
    }

    private void UpdateMovieStreamLocked()
    {
        if (movieClock is null) return;
        if (ReportFailure(movieOutput) || movieClock.Position() is not { } position) {
            StopMovieStream();
            return;
        }

        var offset = position.AudioFrame(movie.SampleRate, int.MaxValue);
        var expected = position.Loop * movieFramesPerLoop + offset;
        if (expected > movieQueuedFrame && (position.SkippedSince(moviePosition) || movieOutput.BufferedFrames == 0)) {
            // A video frame skip needs a seek only if audio itself fell past
            // the submitted timeline. An ordinary render stall leaves it queued.
            movieQueuedFrame = expected;
            movie.SeekFrame(offset);
            if (!StartMovieOutputLocked()) {
                StopMovieStream();
                return;
            }
        }
        moviePosition = position;
    }
}
