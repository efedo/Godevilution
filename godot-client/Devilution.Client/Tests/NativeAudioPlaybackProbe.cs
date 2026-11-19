using System.Diagnostics;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client.Tests;

/** Standalone Godot audio check. Runs the production mixer with a generated WAV and the Dummy driver. */
public partial class NativeAudioPlaybackProbe : Node
{
    public override async void _Ready()
    {
        try {
            Engine.MaxFps = 20;
            var mixer = new NativeAudioMixer { ProcessMode = ProcessModeEnum.Always };
            AddChild(mixer);
            Require(mixer.PlayEffect("sfx/Probe"), mixer.Diagnostic ?? "Could not start the probe voice.");
            var effects = mixer.GetNode<AudioStreamPlayer>("Effects");
            var playback = (AudioStreamGeneratorPlayback)effects.GetStreamPlayback();
            // Measure sustained playback after the driver's startup block and before the voice ends.
            await WaitForPosition(effects, 0.15);
            var initialSkips = Skips(playback);
            await WaitForPosition(effects, 0.80);
            Require(Skips(playback) == initialSkips, "The generator underruns at 20 FPS.");

            var frame = Engine.GetProcessFrames();
            var goal = effects.GetPlaybackPosition() + 0.25;
            var deadline = Stopwatch.StartNew();
            while (effects.GetPlaybackPosition() < goal && deadline.Elapsed < TimeSpan.FromSeconds(3))
                Thread.Sleep(2); // Keep the render thread stalled while the driver consumes the buffer.
            Require(Engine.GetProcessFrames() == frame && effects.GetPlaybackPosition() >= goal,
                "Audio did not advance while the render thread was stalled.");
            Require(Skips(playback) == initialSkips, "The generator underruns when rendering stalls.");

            Require(mixer.PlayDialogue("TEXT_PROBE") && mixer.PlayMusic(NativeMusicTrack.Town),
                "Could not start the probe speech and music streams.");
            var speech = mixer.GetNode<AudioStreamPlayer>("Speech");
            var music = mixer.GetNode<AudioStreamPlayer>("Music");
            Require(effects.Playing && speech.Playing && music.Playing, "Missing pre-mute output.");
            var settings = NativeAudioSettings.Default;
            mixer.SetSettings(settings with { MusicVolume = NativeAudioSettings.MinVolume, SfxVolume = NativeAudioSettings.MinVolume });
            Require(!effects.Playing && !speech.Playing && !music.Playing, "A stream stayed active at minimum volume.");
            Require(AudioServer.IsBusMute(AudioServer.GetBusIndex(NativeAudioMixer.MusicBus))
                && AudioServer.IsBusMute(AudioServer.GetBusIndex(NativeAudioMixer.SoundEffectsBus)), "Minimum volume left a bus enabled.");
            Require(!mixer.Settings.MusicMuted && !mixer.Settings.SfxMuted, "Slider endpoint overwrote a mute switch.");
            mixer.SetSettings(settings with { SfxMuted = true });
            await WaitForPosition(music, 0.15);
            Require(AudioServer.IsBusMute(AudioServer.GetBusIndex(NativeAudioMixer.SoundEffectsBus)) && !mixer.PlayEffect("sfx/Probe"),
                "Raising the slider ignored the saved SFX mute switch.");

            GD.Print("Native audio playback probe passed.");
            GetTree().Quit();
        } catch (Exception error) {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private async Task WaitForPosition(AudioStreamPlayer player, double goal)
    {
        var deadline = Stopwatch.StartNew();
        while (player.GetPlaybackPosition() < goal && deadline.Elapsed < TimeSpan.FromSeconds(4))
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(player.Playing && player.GetPlaybackPosition() >= goal, $"The mixer did not play through {goal} seconds.");
    }

    private static int Skips(AudioStreamGeneratorPlayback playback)
    {
        AudioServer.Lock();
        try { return playback.GetSkips(); }
        finally { AudioServer.Unlock(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
