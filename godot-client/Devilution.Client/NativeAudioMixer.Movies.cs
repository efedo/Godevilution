using Devilution.Client.PresentationAssets;
using NumericsVector = System.Numerics.Vector2;

namespace Devilution.Client;

internal sealed partial class NativeAudioMixer
{
    private const string MovieBus = "Movies";
    private readonly NativeAudioStreamVoice movie = new();
    private Output movieOutput = null!;
    private int movieBusIndex;

    private void InstallMovieOutput()
    {
        movieBusIndex = EnsureBus(MovieBus);
        movieOutput = CreateOutput("MovieAudio", MovieBus);
    }

    private void RefreshMovieVolume()
        => ApplyBus(movieBusIndex, Settings.SfxVolume, EffectsMuted || focusMuted);

    public bool StartMovieStream(NativeWaveReader input, bool loop)
    {
        StopMovieStream();
        movie.Replace(input, NumericsVector.One, loop);
        if (movieOutput.Begin(movie.SampleRate)) {
            SetProcess(true);
            return true;
        }
        movie.Dispose();
        Diagnostic = "Godot could not start native movie audio.";
        return false;
    }

    public void StopMovieStream()
    {
        movieOutput.Stop();
        movie.Dispose();
    }

    private void UpdateMovieStream()
    {
        if (movieOutput.Active && !FeedStream(movie, movieOutput, "native movie"))
            StopMovieStream();
    }
}
