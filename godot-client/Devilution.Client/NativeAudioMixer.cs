using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;
using StereoFrame = System.Numerics.Vector2;

namespace Devilution.Client;

/** Audio resource and mixer API for later authoritative events and client-local UI sounds. */
internal sealed partial class NativeAudioMixer : Node, INativeWorldAudioOutput
{
    public const string EnvironmentVariable = "GODEVILUTION_NATIVE_AUDIO_PACK";
    public const string MusicBus = "Music";
    public const string SoundEffectsBus = "SFX";
    private readonly Dictionary<string, NativeWaveSample> samples = new(StringComparer.Ordinal);
    private readonly NativeAudioStreamVoice speech = new();
    private readonly NativeAudioStreamVoice music = new();
    private Output speechOutput = null!, musicOutput = null!;
    private int sfxBus, musicBus;
    private string? playingSpeech;
    private readonly NativeMusicTransition musicTransition = new();
    private int? admittedMusicLevel;
    private bool musicFailed;
    private bool focusMuted, quietWorld, movieActive, creditsMusic;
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
        driverBurstFrames = NativeAudioRefillPlan.DriverBurstFrames(mixRate,
            AudioServer.GetDriverName() == "Dummy", AudioServer.GetOutputLatency());
        voices = new NativeAudioVoicePool(mixRate);
        effectOutput = CreateOutput("Effects", SoundEffectsBus, ReadEffectFrames);
        speechOutput = CreateOutput("Speech", SoundEffectsBus, speech.Read);
        musicOutput = CreateOutput("Music", MusicBus, music.Read);
        InstallMovieOutput();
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
        ApplyEffectiveMusicBus();
        RefreshMovieVolume();
        if (EffectsMuted && !effectsWereMuted) StopEffects();
        if (MusicMuted && !musicWasMuted) {
            StopMusicOutput();
            musicTransition.Silence();
        }
        if (!MusicMuted && musicWasMuted && musicTransition.Target is not null) {
            musicFailed = false;
            SetProcess(true);
        }
    }

    private NativeAudioSettings EffectiveMusicSettings => Settings.WithCreditsMusic(creditsMusic);
    private bool MusicMuted => EffectiveMusicSettings.MusicOff;

    private void ApplyEffectiveMusicBus()
        => ApplyBus(musicBus, EffectiveMusicSettings.MusicVolume, MusicMuted || !creditsMusic && focusMuted);
    public bool WorldAudioQuiet => quietWorld;
    public bool EffectsMuted => Settings.SfxOff;

    public void SetEffectVolumes(int walking, int autoEquip)
        => (walkingVolume, autoEquipVolume) = (walking, autoEquip);

    public void SetScene(NativeMusicScene scene)
    {
        if (focusMuted != scene.FocusMuted) {
            focusMuted = scene.FocusMuted;
            ApplyEffectiveMusicBus();
            RefreshMovieVolume();
        }
        if (quietWorld != scene.QuietWorld) {
            quietWorld = scene.QuietWorld;
            if (quietWorld) StopEffects();
        }
        var levelChanged = admittedMusicLevel != scene.Level;
        // Native LoadGameLevelStopMusic cuts different-family music before loading.
        // For moves without a prior visible destination, cut as soon as the new level is admitted.
        if (!creditsMusic) {
            if (scene.Movie || scene.CrossFamilyLoad
                || (levelChanged && scene.Level is { } destination && NativeMusicScene.ChangesFamily(admittedMusicLevel, destination)))
                StopMusic();
            FadeMusicTo(scene.Track, retry: levelChanged);
        }
        admittedMusicLevel = scene.Level;
        movieActive = scene.Movie;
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

    public NativeAudioClip? FindWorldClip(string id)
        => Catalog?.TryGetClip(id, out var clip) == true ? clip : null;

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
    {
        lock (refillGate)
            return playingSpeech == id && speechOutput.Active && speechOutput.Failure is null
                && (!speech.AtEnd || speechOutput.PendingAudioFrames > 0)
                || voices.IsPlaying(id, voices.NextFrame - effectOutput.BufferedFrames);
    }

    public void StopSpeech()
    {
        lock (refillGate) {
            speechOutput.Stop();
            speech.Dispose();
            playingSpeech = null;
        }
    }

    public void StopEffects()
    {
        lock (refillGate) {
            StopSpeech();
            StopEffectOutputLocked();
        }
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
        musicFailed = false;
        if (MusicMuted) {
            musicTransition.Silence();
            return true;
        }
        if (BeginMusic(clip)) return true;
        FailMusic();
        return false;
    }

    public void StartCreditsMusic(NativeMusicTrack track)
    {
        creditsMusic = true;
        ApplyEffectiveMusicBus();
        PlayMusic(track);
    }

    public void StopCreditsMusic()
    {
        if (!creditsMusic) return;
        StopMusic();
        creditsMusic = false;
        ApplyEffectiveMusicBus();
    }

    public void StopMusic()
    {
        musicTransition.Request(null);
        musicTransition.Silence();
        musicFailed = false;
        StopMusicOutput();
    }

    private void FadeMusicTo(NativeMusicTrack? track, bool retry)
    {
        if (musicTransition.Target == track && !(retry && musicFailed)) return;
        musicTransition.Request(track);
        musicFailed = false;
        if (!MusicMuted && Catalog is not null) SetProcess(true);
    }

    private void FailMusic()
    {
        // A failed outgoing stream must not prevent a different, already-requested track from starting.
        musicFailed = musicTransition.Current == musicTransition.Target;
        musicTransition.Silence();
        StopMusicOutput();
    }

    public override void _Process(double delta)
    {
        lock (refillGate) {
            RetireEffectOutputLocked();
            if (speechOutput.Active && (ReportFailure(speechOutput) || speech.AtEnd && speechOutput.PendingAudioFrames == 0))
                StopSpeech();
            if (ReportFailure(musicOutput)) FailMusic();
            UpdateMovieStreamLocked();
        }
        if (!MusicMuted && !musicFailed && Catalog is { } catalog) UpdateMusic(delta, catalog);
        if (!effectOutput.Active && !speechOutput.Active && !musicOutput.Active && !movieOutput.Active
            && (MusicMuted || musicFailed || Catalog is null || musicTransition.Current == musicTransition.Target)) SetProcess(false);
    }

    private bool ReportFailure(Output output)
    {
        if (output.Failure is not { } error) return false;
        Diagnostic = error;
        return true;
    }

    private void UpdateMusic(double delta, NativeAudioCatalog catalog)
    {
        var previous = musicTransition.Current;
        var previousGain = musicTransition.Gain;
        musicTransition.Advance(delta);
        if (previous != musicTransition.Current) {
            StopMusicOutput();
            if (musicTransition.Current is { } track) {
                var id = NativeSoundId.Music(track);
                if (!catalog.TryGetClip(id, out var clip)) {
                    Diagnostic = $"Native music track {id} is unavailable.";
                    FailMusic();
                } else if (!BeginMusic(clip)) {
                    FailMusic();
                }
            }
        }
        if (musicOutput.Active && (previous != musicTransition.Current || previousGain != musicTransition.Gain))
            musicOutput.SetGain(musicTransition.Gain);
    }

    private bool BeginMusic(NativeAudioClip clip)
    {
        if (!BeginStream(clip, music, musicOutput, StereoFrame.One, loop: true)) return false;
        musicOutput.SetGain(musicTransition.Gain);
        return true;
    }

    public override void _ExitTree()
    {
        CloseRefillThread();
        // Godot stops the child outputs as they exit. Close files and release the decoded clips here.
        speech.Dispose();
        music.Dispose();
        movie.Dispose();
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
            return StartSample(clip, tiles is not null, singleVoice, position,
                MathF.Pow(10, NativeAudioSettings.BusDecibels(volume) / 20));
        } catch (Exception error) when (IsAudioFileError(error)) {
            Diagnostic = $"Cannot play {clip.Id}: {error.Message}";
            return false;
        }
    }

    private NativeWaveSample GetSample(NativeAudioClip clip)
    {
        if (!samples.TryGetValue(clip.Wave, out var sample))
            samples.Add(clip.Wave, sample = pack!.LoadSample(clip));
        return sample;
    }

    private bool BeginStream(NativeAudioClip clip, NativeAudioStreamVoice voice, Output output, StereoFrame gain, bool loop)
    {
        NativeWaveReader input;
        try {
            input = pack!.OpenStream(clip);
        } catch (Exception error) when (IsAudioFileError(error)) {
            Diagnostic = $"Cannot stream {clip.Id}: {error.Message}";
            return false;
        }
        lock (refillGate) {
            voice.Replace(input, gain, loop);
            if (StartOutputLocked(output, voice.SampleRate, clip.Id)) return true;
            voice.Dispose();
            return false;
        }
    }

    private void StopMusicOutput()
    {
        lock (refillGate) {
            musicOutput.Stop();
            music.Dispose();
        }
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
}
