using Devilution.Client.PresentationAssets;
using StereoFrame = System.Numerics.Vector2;

namespace Devilution.Client;

internal sealed partial class NativeAudioMixer
{
    private NativeAudioVoicePool voices = null!;
    private Output effectOutput = null!;

    private bool StartSample(NativeAudioClip clip, bool positional, bool singleVoice, NativeAudioPosition position, float gain)
    {
        GetSample(clip); // Disk IO must not hold up the producer if another voice is active.
        lock (refillGate) {
            RetireEffectOutputLocked();
            var playedThrough = voices.NextFrame - effectOutput.BufferedFrames;
            if (!voices.TryStart(clip, positional, singleVoice, System.Environment.TickCount64,
                playedThrough, position, GetSample, gain))
                return false;

            if (!effectOutput.Active && !StartOutputLocked(effectOutput, mixRate, "native effects")) {
                StopEffectOutputLocked();
                return false;
            }
            return true;
        }
    }

    private int ReadEffectFrames(Span<StereoFrame> frames)
    {
        var count = voices.Mix(frames);
        voices.AdvanceSilence(frames.Length - count);
        return count;
    }

    private void RetireEffectOutputLocked()
    {
        if (effectOutput.Active && (ReportFailure(effectOutput)
            || !voices.RetireAndHasAudio(voices.NextFrame - effectOutput.BufferedFrames)))
            StopEffectOutputLocked();
    }

    private void StopEffectOutputLocked()
    {
        effectOutput.Stop();
        voices.Stop();
    }
}
