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

    private void InstallMovieOutput()
    {
        movieBusIndex = EnsureBus(MovieBus);
        movieOutput = CreateOutput("MovieAudio", MovieBus);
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
        StopMovieStream();
        movie.Replace(input, NumericsVector.One, loop: false);
        if (!movieOutput.Begin(movie.SampleRate)) {
            movie.Dispose();
            Diagnostic = "Godot could not start native movie audio.";
            return false;
        }
        // Queue the opening samples before the screen starts the media clock.
        // A handoff after this frame's mixer update must start at sample zero.
        if (!FeedStream(movie, movieOutput, "native movie", keepOpenAtEnd: true)) {
            StopMovieStream();
            return false;
        }
        movieClock = clock;
        moviePosition = new(0, 1, 0);
        SetProcess(true);
        return true;
    }

    public void StopMovieStream()
    {
        movieClock = null;
        movieOutput.Stop();
        movie.Dispose();
    }

    private void UpdateMovieStream()
    {
        if (movieClock is null) return;
        if (movieClock.Position() is not { } position) {
            StopMovieStream();
            return;
        }

        var expected = position.AudioFrame(movie.SampleRate, movie.Length);
        var buffered = movieOutput.BufferedFrames;
        var wrapped = position.Loop != moviePosition.Loop;
        var pastBuffer = buffered == 0 && expected > movie.Position;
        if (wrapped || pastBuffer || position.SkippedSince(moviePosition) && expected > movie.Position - buffered) {
            // Discard queued audio from skipped video frames and seek to the same
            // presentation time even if a render stall drained the ring entirely.
            if (buffered > 0 && !movieOutput.Begin(movie.SampleRate)) {
                Diagnostic = "Godot could not resynchronize native movie audio.";
                StopMovieStream();
                return;
            }
            movie.SeekFrame(expected);
        }
        moviePosition = position;
        if (!FeedStream(movie, movieOutput, "native movie", keepOpenAtEnd: true))
            StopMovieStream();
    }
}
