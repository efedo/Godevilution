using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;
using StereoFrame = System.Numerics.Vector2;

namespace Devilution.Client;

/** Audio resource and mixer API for later authoritative events and client-local UI sounds. */
internal sealed partial class NativeAudioMixer : Node
{
    public const string EnvironmentVariable = "GODEVILUTION_NATIVE_AUDIO_PACK";
    public const string MusicBus = "Music";
    public const string SoundEffectsBus = "SFX";
    private const int BlockFrames = 1024;

    private readonly Dictionary<string, NativeWaveSample> samples = new(StringComparer.Ordinal);
    private readonly StereoFrame[] block = new StereoFrame[BlockFrames];
    private readonly Vector2[] godotBlock = new Vector2[BlockFrames];
    private readonly NativeAudioStreamVoice speech = new();
    private readonly NativeAudioStreamVoice music = new();
    private NativeAudioVoicePool voices = null!;
    private Output effectOutput = null!, speechOutput = null!, musicOutput = null!;
    private int mixRate;
    private int sfxBus, musicBus;
    private string? playingSpeech;
    private NativeMusicTrack? requestedMusic;
    private NativeAudioPack? pack;

    public NativeAudioCatalog? Catalog => pack?.Catalog;
    public NativeAudioSettings Settings { get; private set; } = NativeAudioSettings.Default;
    public string? Diagnostic { get; private set; }

    public override void _Ready()
    {
        sfxBus = EnsureBus(SoundEffectsBus);
        musicBus = EnsureBus(MusicBus);
        mixRate = (int)AudioServer.GetMixRate();
        voices = new NativeAudioVoicePool(mixRate);
        effectOutput = CreateOutput("Effects", SoundEffectsBus);
        speechOutput = CreateOutput("Speech", SoundEffectsBus);
        musicOutput = CreateOutput("Music", MusicBus);
        pack = LoadPack();
        SetSettings(Settings);
        SetProcess(false);
    }

    public void SetSettings(NativeAudioSettings settings)
    {
        var previous = Settings;
        Settings = settings.Normalize();
        ApplyBus(sfxBus, Settings.SfxVolume, Settings.SfxMuted);
        ApplyBus(musicBus, Settings.MusicVolume, Settings.MusicMuted);
        if (Settings.SfxMuted && !previous.SfxMuted) StopEffects();
        if (Settings.MusicMuted && !previous.MusicMuted) StopMusicOutput();
        if (!Settings.MusicMuted && previous.MusicMuted && requestedMusic is { } track)
            PlayMusic(track);
    }

    /** Native PrivSoundInit's mask. The caller owns when to preload class or UI samples. */
    public void PreloadEffects(NativeSoundFlags loadMask)
    {
        if (pack is null) return;
        foreach (var clip in pack.Catalog.Data.Clips) {
            if ((clip.Flags & NativeSoundFlags.Stream) != 0 || (clip.Flags & loadMask) == 0) continue;
            try {
                GetSample(clip);
            } catch (Exception error) when (IsAudioFileError(error)) {
                Diagnostic = $"Cannot preload {clip.Id}: {error.Message}";
                return;
            }
        }
    }

    /** No variant RNG runs in the mixer. The ID must name the selected native effect or monster clip. */
    public bool PlayEffect(string id, NativeSoundTiles? tiles = null, bool singleVoice = false)
        => Catalog?.TryGetClip(id, out var clip) == true && !id.StartsWith("music/", StringComparison.Ordinal)
            && PlayEffect(clip, tiles, singleVoice);

    public bool PlayDialogue(string textId, NativeSoundTiles? tiles = null)
        => Catalog?.TryGetDialogue(textId, out var clip) == true && PlayEffect(clip, tiles, singleVoice: false);

    public bool IsEffectPlaying(string id)
        => playingSpeech == id && speechOutput.Active || voices.IsPlaying(id, EffectsPlayedThrough());

    public void StopSpeech()
    {
        speechOutput.Stop();
        speech.Dispose();
        playingSpeech = null;
    }

    public void StopEffects()
    {
        StopSpeech();
        effectOutput.Stop();
        voices.Stop();
    }

    /** Starts one independently streamed loop. Repeating the current request keeps playback position. */
    public bool PlayMusic(NativeMusicTrack track)
    {
        if (requestedMusic == track && musicOutput.Active) return true;
        StopMusicOutput();
        requestedMusic = track;
        if (Catalog?.TryGetClip(NativeSoundId.Music(track), out var clip) != true)
            return false;
        return Settings.MusicMuted || BeginStream(clip, music, musicOutput, StereoFrame.One, loop: true);
    }

    public void StopMusic()
    {
        requestedMusic = null;
        StopMusicOutput();
    }

    public override void _Process(double delta)
    {
        if (effectOutput.Active) {
            if (voices.RetireAndHasAudio(EffectsPlayedThrough())) FeedEffects();
            else effectOutput.Stop();
        }
        if (speechOutput.Active && !FeedStream(speech, speechOutput, playingSpeech!)) StopSpeech();
        if (musicOutput.Active && !FeedStream(music, musicOutput, NativeSoundId.Music(requestedMusic!.Value))) StopMusicOutput();
        if (!effectOutput.Active && !speechOutput.Active && !musicOutput.Active) SetProcess(false);
    }

    public override void _ExitTree()
    {
        // Godot stops the child outputs as they exit. Close files and release the decoded clips here.
        speech.Dispose();
        music.Dispose();
        samples.Clear();
    }

    private bool PlayEffect(NativeAudioClip clip, NativeSoundTiles? tiles, bool singleVoice)
    {
        var position = default(NativeAudioPosition);
        if (Settings.SfxMuted || (tiles is { } where && !NativeAudioPosition.TryCalculate(where, out position)))
            return false;
        if ((clip.Flags & NativeSoundFlags.Stream) != 0) {
            // PlaySfxPriv culls distant effects first. StreamPlay then replaces speech even below VOLUME_MIN.
            StopSpeech();
            if (position.Attenuation < NativeAudioPosition.SpeechAttenuationMin
                || !BeginStream(clip, speech, speechOutput, position.Gains(), loop: false)) return false;
            playingSpeech = clip.Id;
            return true;
        }

        try {
            if (!voices.TryStart(clip, tiles is not null, singleVoice, System.Environment.TickCount64,
                EffectsPlayedThrough(), position, GetSample)) return false;
            if (effectOutput.Active || effectOutput.Begin(mixRate)) {
                SetProcess(true);
                return true;
            }
            voices.Stop();
            Diagnostic = "Godot could not start the native effects output.";
            return false;
        } catch (Exception error) when (IsAudioFileError(error)) {
            Diagnostic = $"Cannot play {clip.Id}: {error.Message}";
            return false;
        }
    }

    private long EffectsPlayedThrough() => voices.NextFrame - effectOutput.BufferedFrames;

    private NativeWaveSample GetSample(NativeAudioClip clip)
    {
        if (!samples.TryGetValue(clip.Wave, out var sample))
            samples.Add(clip.Wave, sample = pack!.LoadSample(clip));
        return sample;
    }

    private bool BeginStream(NativeAudioClip clip, NativeAudioStreamVoice voice, Output output, StereoFrame gain, bool loop)
    {
        try {
            voice.Replace(pack!.OpenStream(clip), gain, loop);
            if (output.Begin(voice.SampleRate)) {
                SetProcess(true);
                return true;
            }
            Diagnostic = $"Godot could not start {clip.Id}.";
        } catch (Exception error) when (IsAudioFileError(error)) {
            Diagnostic = $"Cannot stream {clip.Id}: {error.Message}";
        }
        voice.Dispose();
        return false;
    }

    private void FeedEffects()
    {
        var framesAvailable = Math.Min(effectOutput.FramesAvailable, (mixRate * 45 / 1000) - effectOutput.BufferedFrames);
        while (framesAvailable > 0) {
            var count = voices.Mix(block.AsSpan(0, Math.Min(framesAvailable, BlockFrames)));
            if (count == 0) return;
            if (!Submit(effectOutput, count)) {
                StopEffects();
                Diagnostic = "Godot refused native effect audio frames.";
                return;
            }
            framesAvailable -= count;
        }
    }

    private bool FeedStream(NativeAudioStreamVoice voice, Output output, string id)
    {
        try {
            var framesAvailable = output.FramesAvailable;
            while (!voice.AtEnd && framesAvailable > 0) {
                var count = voice.Read(block.AsSpan(0, Math.Min(framesAvailable, BlockFrames)));
                if (!Submit(output, count)) {
                    Diagnostic = $"Godot refused audio frames for {id}.";
                    return false;
                }
                framesAvailable -= count;
            }
            return !voice.AtEnd || output.BufferedFrames > 0;
        } catch (Exception error) when (IsAudioFileError(error)) {
            Diagnostic = $"Cannot stream {id}: {error.Message}";
            return false;
        }
    }

    private bool Submit(Output output, int count)
    {
        for (var i = 0; i < count; i++)
            godotBlock[i] = new Vector2(block[i].X, block[i].Y);
        return output.Push(godotBlock.AsSpan(0, count));
    }

    private void StopMusicOutput()
    {
        musicOutput.Stop();
        music.Dispose();
    }

    private NativeAudioPack? LoadPack()
    {
        var configured = System.Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configured)) return null;
        if (!PresentationAssetPath.TryNormalizeResourcePath(configured, out var resource, out var diagnostic)) {
            Diagnostic = diagnostic;
            return null;
        }
        try {
            return NativeAudioPack.Open(ProjectSettings.GlobalizePath(resource));
        } catch (Exception error) when (IsAudioFileError(error)) {
            Diagnostic = error.Message;
            return null;
        }
    }

    private static bool IsAudioFileError(Exception error)
        => error is IOException or UnauthorizedAccessException or InvalidDataException;

    private Output CreateOutput(string name, string bus)
    {
        var player = new AudioStreamPlayer { Name = name, Bus = bus };
        AddChild(player);
        return new Output(player);
    }

    private static int EnsureBus(string name)
    {
        var index = AudioServer.GetBusIndex(name);
        if (index >= 0) return index;
        index = AudioServer.BusCount;
        AudioServer.AddBus();
        AudioServer.SetBusName(index, name);
        return index;
    }

    private static void ApplyBus(int index, int volume, bool muted)
    {
        AudioServer.SetBusVolumeDb(index, NativeAudioSettings.BusDecibels(volume));
        AudioServer.SetBusMute(index, muted);
    }

    private sealed class Output(AudioStreamPlayer player)
    {
        private AudioStreamGeneratorPlayback? playback;
        private int capacity;
        public bool Active => playback is not null;
        public int FramesAvailable => playback?.GetFramesAvailable() ?? 0;
        public int BufferedFrames => capacity - FramesAvailable;

        public bool Begin(int rate)
        {
            Stop();
            if (player.Stream is not AudioStreamGenerator generator || generator.MixRate != rate) {
                player.Stream = new AudioStreamGenerator {
                    MixRateMode = AudioStreamGenerator.AudioStreamGeneratorMixRate.Custom,
                    MixRate = rate, BufferLength = 0.12f,
                };
            }
            player.Play();
            playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
            capacity = FramesAvailable;
            if (capacity > 0) return true;
            Stop();
            return false;
        }

        public bool Push(ReadOnlySpan<Vector2> frames) => playback?.PushBuffer(frames) == true;

        public void Stop()
        {
            if (playback is not null || player.Playing) player.Stop();
            playback?.Dispose();
            playback = null;
            capacity = 0;
        }
    }
}
