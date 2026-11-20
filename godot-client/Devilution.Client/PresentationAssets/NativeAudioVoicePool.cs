using System.Numerics;

namespace Devilution.Client.PresentationAssets;

/** Mixes short samples onto one bus. Frame cursors distinguish submitted audio from audio already drained. */
internal sealed class NativeAudioVoicePool(int mixRate, int capacity = 64)
{
    public const int ThrottleMilliseconds = 80;
    private readonly Voice[] voices = new Voice[capacity];
    private readonly Dictionary<string, long> lastStart = new(StringComparer.Ordinal);
    public long NextFrame { get; private set; }

    private readonly record struct Voice(string? Id, NativeWaveSample? Sample, bool Primary, long Start, long End, Vector2 Gain)
    {
        public bool Pending(long playedThrough) => Sample is not null && End > playedThrough;
    }

    /** PlaySfxPriv permits copies for Misc. Monster and ordinary effect sounds wait for their primary voice. */
    public bool TryStart(NativeAudioClip clip, bool positional, bool singleVoice, long now, long playedThrough,
        NativeAudioPosition position, Func<NativeAudioClip, NativeWaveSample> loadSample, float gain = 1)
    {
        if ((clip.Flags & NativeSoundFlags.Stream) != 0) return false;
        var free = -1;
        var primaryPlaying = false;
        for (var i = 0; i < voices.Length; i++) {
            if (voices[i].Pending(playedThrough)) {
                primaryPlaying |= voices[i].Primary && voices[i].Id == clip.Id;
            } else if (free < 0) {
                free = i;
            }
        }
        if (free < 0 || primaryPlaying && (singleVoice || (clip.Flags & NativeSoundFlags.Misc) == 0))
            return false;

        // PlaySfxLoc resets start_tc for these exact IDs (after the caller chooses its variant).
        var resetThrottle = positional && clip.Id is "sfx/Walk" or "sfx/ShootBow" or "sfx/CastSpell" or "sfx/Swing";
        if (!resetThrottle && lastStart.TryGetValue(clip.Id, out var previous) && now - previous < ThrottleMilliseconds)
            return false;

        var sample = loadSample(clip);
        var duration = ((long)sample.Format.Frames * mixRate + sample.Format.SampleRate - 1) / sample.Format.SampleRate;
        voices[free] = new Voice(clip.Id, sample, !primaryPlaying, NextFrame, NextFrame + duration, position.Gains() * gain);
        lastStart[clip.Id] = now;
        return true;
    }

    public bool IsPlaying(string id, long playedThrough)
    {
        foreach (var voice in voices) {
            if (voice.Primary && voice.Id == id && voice.Pending(playedThrough)) return true;
        }
        return false;
    }

    public bool RetireAndHasAudio(long playedThrough)
    {
        var pending = false;
        for (var i = 0; i < voices.Length; i++) {
            if (voices[i].Pending(playedThrough)) pending = true;
            else voices[i] = default;
        }
        return pending;
    }

    public int Mix(Span<Vector2> output)
    {
        var end = NextFrame;
        foreach (var voice in voices) end = Math.Max(end, voice.End);
        var count = (int)Math.Min(output.Length, end - NextFrame);
        output[..count].Clear();
        foreach (var voice in voices) {
            if (voice.Sample is not { } sample || voice.End <= NextFrame) continue;
            var remaining = (int)Math.Min(count, voice.End - NextFrame);
            var rate = sample.Format.SampleRate;
            var phase = (NextFrame - voice.Start) * rate;
            for (var i = 0; i < remaining; i++, phase += rate) {
                var (index, fraction) = Math.DivRem(phase, mixRate);
                var channel = sample.Frame((int)index);
                if (fraction != 0 && index + 1 < sample.Format.Frames)
                    channel = Vector2.Lerp(channel, sample.Frame((int)index + 1), (float)fraction / mixRate);
                output[i] += channel * voice.Gain;
            }
        }
        NextFrame += count;
        return count;
    }

    public void AdvanceSilence(int frames) => NextFrame += frames;

    public void Stop() => Array.Clear(voices);
}

/** Only the reader's bounded decode block is resident. Replace closes the previous stream immediately. */
internal sealed class NativeAudioStreamVoice : IDisposable
{
    private NativeWaveReader? reader;
    private Vector2 gain;
    private bool loop;

    public int SampleRate => reader?.Format.SampleRate ?? 0;
    public int Position => reader?.Position ?? 0;
    public int Length => reader?.Format.Frames ?? 0;
    public void SeekFrame(int frame) => reader?.SeekFrame(frame);
    public bool AtEnd => reader is null || (!loop && reader.AtEnd);

    public void Replace(NativeWaveReader? source, Vector2 gain, bool loop)
    {
        reader?.Dispose();
        reader = source;
        this.gain = gain;
        this.loop = loop;
    }

    public int Read(Span<Vector2> output)
    {
        if (reader is null) return 0;
        var count = reader.ReadFrames(output, loop);
        if (gain != Vector2.One) {
            for (var i = 0; i < count; i++) output[i] *= gain;
        }
        return count;
    }

    public void Dispose() => Replace(null, default, false);
}
