using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;
using System.Runtime.CompilerServices;

namespace Devilution.Client.Tests;

/** Standalone Godot audio check. A stopped playback fades out on the audio thread and still reads its generator. */
public partial class NativeAudioShutdownProbe : Node
{
    public override async void _Ready()
    {
        try {
            for (var i = 0; i < 2; i++) AddChild(new NativeAudioMixer { ProcessMode = ProcessModeEnum.Always });
            foreach (var mixer in GetChildren().Cast<NativeAudioMixer>())
                Require(mixer.PlayEffect("sfx/Probe") && mixer.PlayDialogue("TEXT_PROBE") && mixer.PlayMusic(NativeMusicTrack.Town),
                    mixer.Diagnostic ?? "Could not start the probe streams.");
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);

            var first = (NativeAudioMixer)GetChild(0);
            // The second clip has another sample rate, so the mixer replaces the generator.
            await RequireGeneratorOutlivesItsPlayback(first.GetNode<AudioStreamPlayer>("Speech"),
                () => Require(first.PlayDialogue("TEXT_PROBE_LOW"), "Could not change the speech sample rate."), thenReleased: true);
            await RequireGeneratorOutlivesItsPlayback(first.GetNode<AudioStreamPlayer>("Music"), first.Free,
                thenReleased: false); // This method still refers to the freed mixer, and so to its playback.

            GD.Print("Native audio shutdown probe passed.");
            GetTree().Quit(); // The second mixer is still playing.
        } catch (Exception error) {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    /** Godot's playback holds a raw generator pointer, so every native reference to the playback must keep it alive. */
    private async Task RequireGeneratorOutlivesItsPlayback(AudioStreamPlayer output, Action retire, bool thenReleased)
    {
        // A native array stands in for the audio server's reference, without the timing of its mix.
        using var held = new Godot.Collections.Array();
        var generator = Hold(output, held);
        retire();
        await Collect();
        Require(IsInstanceIdValid(generator), "The generator was freed before its playback.");
        if (!thenReleased) return;
        held.Clear();
        await Collect();
        Require(!IsInstanceIdValid(generator), "The generator outlived its playback.");
    }

    // Keeps the managed wrappers out of the async frame, where they would hold the generator themselves.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong Hold(AudioStreamPlayer output, Godot.Collections.Array held)
    {
        held.Add(output.GetStreamPlayback());
        return output.Stream.GetInstanceId();
    }

    private async Task Collect()
    {
        // The audio server drops a finished playback on a later frame.
        for (var i = 0; i < 5; i++) {
            await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
