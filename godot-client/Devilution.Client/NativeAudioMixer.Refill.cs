using System.Buffers;
using Devilution.Client.PresentationAssets;
using Godot;
using StereoFrame = System.Numerics.Vector2;

namespace Devilution.Client;

internal sealed partial class NativeAudioMixer
{
    private delegate int ReadFrames(Span<StereoFrame> frames);
    private const int BlockFrames = 1024;
    private readonly bool automaticRefill;
    private readonly object refillGate = new();
    private readonly AutoResetEvent refillWake = new(false);
    private readonly StereoFrame[] block = new StereoFrame[BlockFrames];
    private readonly Vector2[] godotBlock = new Vector2[BlockFrames];
    private Thread? refillThread;
    private bool refillClosing;
    private int mixRate, driverBurstFrames;

    public NativeAudioMixer() : this(automaticRefill: true) { }

    // Unit tests step the same producer against a simulated driver.
    internal NativeAudioMixer(bool automaticRefill) => this.automaticRefill = automaticRefill;

    private bool StartOutputLocked(Output output, int rate, string id)
    {
        var plan = NativeAudioRefillPlan.Create(rate, mixRate, driverBurstFrames, effect: output == effectOutput);
        var initial = ArrayPool<StereoFrame>.Shared.Rent(plan.TargetFrames);
        var converted = ArrayPool<Vector2>.Shared.Rent(plan.TargetFrames);
        try {
            var frames = converted.AsSpan(0, plan.TargetFrames);
            var audio = PrepareFrames(output, initial.AsSpan(0, frames.Length), frames);
            if (!output.Begin(plan, id, frames, audio)) {
                Diagnostic = $"Godot could not start audio for {id}.";
                return false;
            }
            if (automaticRefill && refillThread is null) {
                refillThread = new Thread(RefillLoop) {
                    IsBackground = true, Name = "Native audio refill", Priority = ThreadPriority.AboveNormal,
                };
                refillThread.Start();
            }
            refillWake.Set();
            SetProcess(true);
            return true;
        } catch (Exception error) when (IsAudioFileError(error)) {
            Diagnostic = $"Cannot stream {id}: {error.Message}";
            return false;
        } finally {
            ArrayPool<Vector2>.Shared.Return(converted);
            ArrayPool<StereoFrame>.Shared.Return(initial);
        }
    }

    private void RefillLoop()
    {
        for (var wait = RefillAudio(); wait != 0; wait = RefillAudio())
            refillWake.WaitOne(wait);
    }

    // One producer owns the decode cursors and the ring writes. The scene thread
    // only starts/stops outputs, changes gain, and retires finished or failed playback.
    internal int RefillAudio()
    {
        lock (refillGate) {
            if (refillClosing) return 0;
            var active = RefillOutputLocked(effectOutput);
            active |= RefillOutputLocked(speechOutput);
            active |= RefillOutputLocked(musicOutput);
            active |= RefillOutputLocked(movieOutput);
            return active ? NativeAudioRefillPlan.WakeMilliseconds : Timeout.Infinite;
        }
    }

    private bool RefillOutputLocked(Output output)
    {
        if (!output.Active || output.Failure is not null) return false;
        try {
            var remaining = output.Plan.FramesToWrite(output.BufferedFrames);
            while (remaining > 0) {
                var frames = godotBlock.AsSpan(0, Math.Min(BlockFrames, remaining));
                var count = PrepareFrames(output, block.AsSpan(0, frames.Length), frames);
                if (!output.Push(frames, count)) {
                    output.Failure = $"Godot refused audio frames for {output.Id}.";
                    return false;
                }
                remaining -= frames.Length;
            }
            return true;
        } catch (Exception error) when (IsAudioFileError(error)) {
            output.Failure = $"Cannot stream {output.Id}: {error.Message}";
            return false;
        }
    }

    private static int PrepareFrames(Output output, Span<StereoFrame> source, Span<Vector2> converted)
    {
        var count = output.Read(source);
        for (var i = 0; i < count; i++) converted[i] = new Vector2(source[i].X, source[i].Y);
        // Keep the generator fed through a finite clip's tail while the scene
        // thread is stalled. The padding does not count as pending speech.
        converted[count..].Clear();
        return count;
    }

    private void CloseRefillThread()
    {
        lock (refillGate) refillClosing = true;
        refillWake.Set();
        refillThread?.Join();
        refillWake.Dispose();
    }

    private Output CreateOutput(string name, string bus, ReadFrames read)
    {
        var player = new AudioStreamPlayer { Name = name, Bus = bus };
        AddChild(player);
        return new Output(player, read);
    }

    private sealed class Output(AudioStreamPlayer player, ReadFrames read)
    {
        private AudioStreamGeneratorPlayback? playback;
        private int capacity, trailingSilence;
        private long submittedFrames;
        public ReadFrames Read { get; } = read;
        public NativeAudioRefillPlan Plan { get; private set; }
        public string Id { get; private set; } = "";
        public string? Failure { get; set; }
        public bool Active => playback is not null;
        public int PendingAudioFrames => Math.Max(0, BufferedFrames - trailingSilence);
        public long PlayedFrames => submittedFrames - BufferedFrames;
        public int BufferedFrames {
            get {
                if (playback is null) return 0;
                AudioServer.Lock();
                try { return capacity - playback.GetFramesAvailable(); }
                finally { AudioServer.Unlock(); }
            }
        }

        public bool Begin(NativeAudioRefillPlan plan, string id, ReadOnlySpan<Vector2> initial, int audio)
        {
            Stop();
            Plan = plan;
            Id = id;
            if (player.Stream is not AudioStreamGenerator generator || generator.MixRate != plan.SampleRate) {
                player.Stream = generator = new AudioStreamGenerator {
                    MixRateMode = AudioStreamGenerator.AudioStreamGeneratorMixRate.Custom,
                    MixRate = plan.SampleRate, BufferLength = plan.BufferLength,
                };
            }
            // Publish a primed generator atomically with respect to the first mix.
            // PCM decoding, resampling and conversion are outside the driver lock.
            AudioServer.Lock();
            try {
                player.Play();
                playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
                // A stopped playback fades out on the audio thread, even while Godot quits, and reads its generator
                // through a raw pointer. The metadata reference keeps the generator alive for as long as the playback.
                playback?.SetMeta("generator", generator);
                capacity = playback?.GetFramesAvailable() ?? 0;
                if (capacity >= initial.Length && playback!.PushBuffer(initial)) {
                    trailingSilence = initial.Length - audio;
                    submittedFrames = initial.Length;
                    return true;
                }
            } finally {
                AudioServer.Unlock();
            }
            Stop();
            return false;
        }

        public void SetGain(float gain) => player.VolumeDb = Mathf.LinearToDb(Math.Max(gain, 0.0001f));

        public bool Push(ReadOnlySpan<Vector2> frames, int audio)
        {
            // Godot's generator ring uses ordinary read/write cursors shared with the driver.
            AudioServer.Lock();
            try {
                if (!playback!.PushBuffer(frames)) return false;
            } finally {
                AudioServer.Unlock();
            }
            submittedFrames += frames.Length;
            trailingSilence = Math.Min(Plan.TargetFrames, (audio == 0 ? trailingSilence : 0) + frames.Length - audio);
            return true;
        }

        public void Stop()
        {
            if (playback is not null || player.Playing) player.Stop();
            playback?.Dispose();
            playback = null;
            capacity = trailingSilence = 0;
            submittedFrames = 0;
            Failure = null;
        }
    }
}
