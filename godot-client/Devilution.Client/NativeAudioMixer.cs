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
    private readonly NativeMusicTransition musicTransition = new();
    private string? playingMusic;
    private bool focusMuted, quietWorld, movieActive;
    private int walkingVolume, autoEquipVolume;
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
        var musicWasMuted = MusicMuted;
        var effectsWereMuted = EffectsMuted;
        Settings = settings.Normalize();
        ApplyBus(sfxBus, Settings.SfxVolume, EffectsMuted);
        ApplyBus(musicBus, Settings.MusicVolume, MusicMuted || focusMuted);
        if (EffectsMuted && !effectsWereMuted) StopEffects();
        if (MusicMuted && !musicWasMuted) {
            StopMusicOutput();
            musicTransition.Silence();
        }
        if (!MusicMuted && musicWasMuted && musicTransition.Target is not null)
            SetProcess(true);
    }

    private bool MusicMuted => Settings.MusicMuted || Settings.MusicVolume == NativeAudioSettings.MinVolume;
    public bool WorldAudioQuiet => quietWorld;
    private bool EffectsMuted => Settings.SfxMuted || Settings.SfxVolume == NativeAudioSettings.MinVolume;

    public void SetEffectVolumes(int walking, int autoEquip)
        => (walkingVolume, autoEquipVolume) = (walking, autoEquip);

    public void SetScene(NativeMusicScene scene)
    {
        if (focusMuted != scene.FocusMuted) {
            focusMuted = scene.FocusMuted;
            AudioServer.SetBusMute(musicBus, MusicMuted || focusMuted);
        }
        if (quietWorld != scene.QuietWorld) {
            quietWorld = scene.QuietWorld;
            if (quietWorld) StopEffects();
        }
        movieActive = scene.Movie;
        if (movieActive) StopMusic();
        else FadeMusicTo(scene.Track);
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
        => !quietWorld && Catalog?.TryGetClip(id, out var clip) == true && !id.StartsWith("music/", StringComparison.Ordinal)
            && PlayEffect(clip, tiles, singleVoice);

    public bool PlayInterface(string id, bool autoEquip = false)
        => !focusMuted && !movieActive && Catalog?.TryGetClip(id, out var clip) == true
            && PlayEffect(clip, null, singleVoice: false, autoEquip);

    public bool PlayDialogue(string textId, NativeSoundTiles? tiles = null)
        => !quietWorld && Catalog?.TryGetDialogue(textId, out var clip) == true && PlayEffect(clip, tiles, singleVoice: false);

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
        if (musicTransition.Current == track && musicOutput.Active) {
            musicTransition.Request(track);
            return true;
        }
        if (Catalog?.TryGetClip(NativeSoundId.Music(track), out var clip) != true) return false;
        musicTransition.StartImmediately(track);
        if (MusicMuted) {
            musicTransition.Silence();
            return true;
        }
        return BeginMusic(clip);
    }

    public void StopMusic()
    {
        musicTransition.Request(null);
        musicTransition.Silence();
        StopMusicOutput();
    }

    private void FadeMusicTo(NativeMusicTrack? track)
    {
        if (musicTransition.Target == track) return;
        musicTransition.Request(track);
        if (!MusicMuted && Catalog is not null) SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (effectOutput.Active) {
            if (voices.RetireAndHasAudio(EffectsPlayedThrough())) FeedEffects();
            else effectOutput.Stop();
        }
        if (speechOutput.Active && !FeedStream(speech, speechOutput, playingSpeech!)) StopSpeech();
        if (!MusicMuted && Catalog is { } catalog) UpdateMusic(delta, catalog);
        if (!effectOutput.Active && !speechOutput.Active && !musicOutput.Active
            && (MusicMuted || Catalog is null || musicTransition.Current == musicTransition.Target)) SetProcess(false);
    }

    private void UpdateMusic(double delta, NativeAudioCatalog catalog)
    {
        var previous = musicTransition.Current;
        var previousGain = musicTransition.Gain;
        musicTransition.Advance(delta);
        if (previous != musicTransition.Current) {
            StopMusicOutput();
            if (musicTransition.Current is { } track && catalog.TryGetClip(NativeSoundId.Music(track), out var clip))
                BeginMusic(clip);
        }
        if (musicOutput.Active) {
            if (previous != musicTransition.Current || previousGain != musicTransition.Gain)
                musicOutput.SetGain(musicTransition.Gain);
            if (!FeedStream(music, musicOutput, playingMusic!)) StopMusicOutput();
        }
    }

    private bool BeginMusic(NativeAudioClip clip)
    {
        if (!BeginStream(clip, music, musicOutput, StereoFrame.One, loop: true)) return false;
        playingMusic = clip.Id;
        musicOutput.SetGain(musicTransition.Gain);
        return true;
    }

    public override void _ExitTree()
    {
        // Godot stops the child outputs as they exit. Close files and release the decoded clips here.
        speech.Dispose();
        music.Dispose();
        samples.Clear();
    }

    private bool PlayEffect(NativeAudioClip clip, NativeSoundTiles? tiles, bool singleVoice, bool autoEquip = false)
    {
        var position = default(NativeAudioPosition);
        var volume = autoEquip ? autoEquipVolume : clip.Id == "sfx/Walk" ? walkingVolume : NativeAudioSettings.MaxVolume;
        if (EffectsMuted || volume == NativeAudioSettings.MinVolume || (tiles is { } where && !NativeAudioPosition.TryCalculate(where, out position)))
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
                EffectsPlayedThrough(), position, GetSample, MathF.Pow(10, NativeAudioSettings.BusDecibels(volume) / 20))) return false;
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
        playingMusic = null;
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

        public void SetGain(float gain) => player.VolumeDb = Mathf.LinearToDb(Math.Max(gain, 0.0001f));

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
