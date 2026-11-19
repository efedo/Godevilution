using Devilution.Client.PresentationAssets;
using Godot;
using StereoFrame = System.Numerics.Vector2;

namespace Devilution.Client;

internal sealed partial class NativeAudioMixer
{
    private const int EffectBufferMilliseconds = 60;
    private const int EffectRefillMilliseconds = 8;
    private readonly object effectGate = new();
    private readonly AutoResetEvent effectWake = new(false);
    private readonly StereoFrame[] effectBlock = new StereoFrame[BlockFrames];
    private readonly Vector2[] effectGodotBlock = new Vector2[BlockFrames];
    private NativeAudioVoicePool voices = null!;
    private Output effectOutput = null!;
    private Thread? effectThread;
    private bool effectThreadClosing, effectOutputDrained, effectBufferFailed;
    private int mixRate;

    private bool StartSample(NativeAudioClip clip, bool positional, bool singleVoice, NativeAudioPosition position, float gain)
    {
        GetSample(clip); // Disk IO must not hold up the producer if another voice is active.
        lock (effectGate) {
            if (effectOutputDrained || effectBufferFailed) RetireEffectOutputLocked();
            var now = System.Environment.TickCount64;
            var playedThrough = voices.NextFrame - ReadEffectBuffer();
            if (!voices.TryStart(clip, positional, singleVoice, now, playedThrough, position, GetSample, gain))
                return false;

            if (!effectOutput.Active) {
                if (!effectOutput.Begin(mixRate) || !FeedEffects(ReadEffectBuffer())) {
                    StopEffectOutputLocked();
                    Diagnostic = "Godot could not start the native effects output.";
                    return false;
                }
            }

            if (effectThread is null) {
                effectThread = new Thread(RefillEffects) { IsBackground = true, Name = "Native sound effects" };
                effectThread.Start();
            }
            effectWake.Set();
            // The main thread only retires players, including a player that finished between renders.
            SetProcess(true);
            return true;
        }
    }

    private bool IsSamplePlaying(string id)
    {
        lock (effectGate)
            return voices.IsPlaying(id, voices.NextFrame - ReadEffectBuffer());
    }

    private void RefillEffects()
    {
        while (true) {
            int wait = Timeout.Infinite;
            lock (effectGate) {
                if (effectThreadClosing) return;
                if (effectOutput.Active && !effectOutputDrained && !effectBufferFailed) {
                    var buffered = ReadEffectBuffer();
                    effectOutputDrained = !voices.RetireAndHasAudio(voices.NextFrame - buffered);
                    if (!effectOutputDrained) {
                        effectBufferFailed = !FeedEffects(buffered);
                        if (!effectBufferFailed) wait = EffectRefillMilliseconds;
                    }
                }
            }
            effectWake.WaitOne(wait);
        }
    }

    private bool RetireEffectOutput()
    {
        lock (effectGate) {
            RetireEffectOutputLocked();
            return effectOutput.Active;
        }
    }

    private void RetireEffectOutputLocked()
    {
        if (effectBufferFailed) Diagnostic = "Godot refused native effect audio frames.";
        if (effectBufferFailed || effectOutputDrained) StopEffectOutputLocked();
    }

    private void StopEffectOutputLocked()
    {
        effectOutput.Stop();
        voices.Stop();
        effectOutputDrained = effectBufferFailed = false;
    }

    private void CloseEffectThread()
    {
        lock (effectGate) effectThreadClosing = true;
        effectWake.Set();
        effectThread?.Join();
        effectWake.Dispose();
    }

    private int ReadEffectBuffer()
    {
        if (!effectOutput.Active) return 0;
        // The generator's buffer is shared with Godot's audio driver. Keep the driver
        // lock around cursor reads and writes, with resampling outside that lock.
        AudioServer.Lock();
        try { return effectOutput.BufferedFrames; }
        finally { AudioServer.Unlock(); }
    }

    private bool FeedEffects(int buffered)
    {
        var remaining = Math.Min(effectOutput.Capacity, mixRate * EffectBufferMilliseconds / 1000) - buffered;
        while (remaining > 0) {
            var count = voices.Mix(effectBlock.AsSpan(0, Math.Min(remaining, BlockFrames)));
            if (count == 0) break;
            ConvertSampleFrames(effectBlock, effectGodotBlock, count);
            AudioServer.Lock();
            try {
                if (!effectOutput.Push(effectGodotBlock.AsSpan(0, count))) return false;
            } finally {
                AudioServer.Unlock();
            }
            remaining -= count;
        }
        return true;
    }
}
