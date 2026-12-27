using System.Diagnostics;
using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private sealed record EndingMovieCapture(string Movie, double MovieSeconds, double PlayedSeconds,
        double AudioSeconds, double MusicSeconds, string[] Frames);

    /** Watches the queued ending play in the window: both movies to their end, then the credits until Escape. */
    private async Task<EndingMovieCapture[]> CaptureNativeEndingAsync(Main main, string directory)
    {
        const double frameSeconds = 5, creditsSeconds = 45, driftSeconds = 1;
        var screens = main.GetNodeOrNull<NativeScreenPresentation>("NativeScreens");
        Require(screens is { HasMovies: true }, "The windowed ending needs the native movie pack.");
        var mixer = main.GetNode<NativeAudioMixer>("NativeAudio");
        var music = mixer.GetNode<AudioStreamPlayer>("Music");
        var program = main.ObservedDiabloEnding!;
        var captures = new List<EndingMovieCapture>();
        for (var index = 0; index < program.Length; index++) {
            var step = program[index];
            await Until(() => screens!.ObservedMovie == step.Id, $"The {step.Id} ending movie did not start.", 10);
            var movieSeconds = screens!.ObservedMovieSeconds;
            var limit = step.Loop ? creditsSeconds : movieSeconds + 15;
            var clock = Stopwatch.StartNew();
            var movieAudio = new PresentationCaptureEvidence.Playback();
            var musicAudio = new PresentationCaptureEvidence.Playback();
            var frames = new List<string>();
            var pictures = 0;
            var next = 1.0;
            while (screens.ObservedMovie == step.Id && clock.Elapsed.TotalSeconds < limit) {
                var decoded = mixer.ObserveMoviePlayback();
                movieAudio.Observe(decoded.HasValue, decoded?.DecodedSeconds ?? 0, decoded?.OutputGeneration ?? 0);
                musicAudio.Observe(music.Playing && !AudioServer.IsBusMute(AudioServer.GetBusIndex(music.Bus)), music.GetPlaybackPosition());
                if (clock.Elapsed.TotalSeconds >= next) {
                    var file = FormattableString.Invariant($"ending-{index + 1:00}-{step.Id.ToString().ToLowerInvariant()}-{next:000}s.png");
                    if (screens.ObservedMovieHasPicture) pictures++;
                    await Capture(System.IO.Path.Combine(directory, file));
                    frames.Add(file);
                    next += frameSeconds;
                }
                await Frame();
            }
            var played = clock.Elapsed.TotalSeconds;
            captures.Add(new(step.Id.ToString(), movieSeconds, played, movieAudio.AdvancingSeconds, musicAudio.AdvancingSeconds, [.. frames]));
            GD.Print(FormattableString.Invariant(
                $"Ending movie {step.Id}: {played:F1} of {movieSeconds:F1} s, audio {movieAudio.AdvancingSeconds:F1} s, music {musicAudio.AdvancingSeconds:F1} s, {pictures}/{frames.Count} frames with a picture."));
            Require(pictures > 0, $"The {step.Id} ending movie showed no picture.");
            if (step.Loop) {
                Require(screens.ObservedMovie == step.Id, "The credits stopped before anyone skipped them.");
                Require(musicAudio.AdvancingSeconds > 0, "The credits played without their music.");
                await PressAcceptanceKey(Key.Escape);
                await Until(() => !screens.IsPlayingMovie, "Escape did not end the credits.", 5);
            } else {
                Require(screens.ObservedMovie != step.Id && played >= movieSeconds - driftSeconds,
                    $"The {step.Id} ending movie did not play for its full length.");
                Require(movieAudio.AdvancingSeconds > 0, $"The {step.Id} ending movie played without sound.");
            }
        }
        return [.. captures];
    }
}
