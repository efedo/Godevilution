using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/** Nonblocking modal layer; the authoritative client continues polling behind a native screen. */
internal sealed partial class NativeScreenPresentation : CanvasLayer
{
    public const string EnvironmentVariable = "GODEVILUTION_NATIVE_MOVIE_PACK";
    private readonly NativeLoadFade loading = new();
    private NativeUiAssets ui = null!;
    private NativeMoviePack? pack;
    private NativeAudioMixer audio = null!;
    private Action<bool> movieAudio = null!;
    private Action restartTown = null!;

    private ColorRect background = null!, cover = null!, progress = null!, deathTint = null!;
    private Control cutscene = null!;
    private TextureRect wide = null!, backdrop = null!, picture = null!;
    private Label deathText = null!;
    private Button restart = null!;
    private Label restartPrompt = null!;
    private NativeCutscene? boundCutscene;
    private NativeMovieReader? reader;
    private byte[] rgb = [];
    private ImageTexture? movieTexture;
    private NativeMovieStep[] program = [];
    private int nextMovie;
    private double time;
    private NativeMovieClock? mediaClock;
    private long mediaLoop;
    private TaskCompletionSource? movieDone;
    private Action<NativeMovie>? completedMovie;
    private bool sceneFade;
    private MoviePhase moviePhase;
    private Input.MouseModeEnum? savedMouseMode;
    private Rect2 deathWorld;
    private bool death, restartReady, fallbackRed, rendering, deathFontsSet;

    public ClientScaling Scaling { get; set; }
    public bool HasMovies => pack is not null;
    public ReadOnlyMemory<byte> DeathTranslation => ui.Catalog?.Translation("gendata/pause.trn") ?? default;
    public bool IsPlayingMovie => movieDone is not null;
    internal NativeMovie? ObservedMovie => moviePhase == MoviePhase.Playing ? program[nextMovie - 1].Id : null;
    internal bool ObservedMovieHasPicture => ObservedMovie is not null && rgb.AsSpan().ContainsAnyExcept((byte)0);
    internal bool LoadingArtVisible => cutscene.Visible && backdrop.Texture is not null && !cover.Visible;
    internal bool DeathRestartVisible => restart.Visible || restartPrompt.Visible;
    /** Classic draws DrawDeathText's prompt as plain text; Esc restarts, as the key it names. */
    public bool Classic { get; set; }
    public bool BlocksGameplay => IsPlayingMovie || loading.Phase != NativeLoadPhase.Idle;

    public void Configure(NativeAudioMixer mixer, Action<bool> setMovieAudio, Action onRestart)
        => (audio, movieAudio, restartTown) = (mixer, setMovieAudio, onRestart);

    public override void _Ready()
    {
        Layer = 30;
        ProcessMode = ProcessModeEnum.Always;
        ui = new NativeUiAssets();
        pack = LoadMoviePack();
        background = FullScreenColor(Colors.Black);
        cutscene = new Control { MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = Control.TextureFilterEnum.Nearest, Size = new(640, 480), Visible = false };
        AddChild(cutscene);
        wide = AddTexture(cutscene);
        backdrop = AddTexture(cutscene);
        progress = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
        cutscene.AddChild(progress);
        var surface = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(surface);
        picture = AddTexture(surface);
        cover = FullScreenColor(Colors.Black);
        deathTint = FullScreenColor(new Color(0.35f, 0.02f, 0.02f, 0.42f));
        deathText = new Label { Text = "You have died", HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        restart = new Button { Text = "Press ESC to restart in town.", Flat = true, Visible = false,
            FocusMode = Control.FocusModeEnum.None };
        restartPrompt = new Label { Text = restart.Text, HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        AddChild(deathText);
        AddChild(restart);
        AddChild(restartPrompt);
        restart.Pressed += restartTown;
    }

    public void ObserveLoad(NativeLoadObservation observation)
    {
        if (ui.Catalog is not null) loading.Observe(observation);
    }

    public void ShowDeath(bool visible, bool ready, Rect2 worldBounds, bool tintedByWorld)
        => (death, restartReady, deathWorld, fallbackRed) = (visible, ready, worldBounds, !tintedByWorld);

    public Task Play(NativeMovieStep[] steps, bool fadeWorld = false, Action<NativeMovie>? completed = null)
    {
        if (pack is null || steps.Length == 0) return Task.CompletedTask;
        if (movieDone is { } playing) return playing.Task;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        movieDone = completion;
        program = steps;
        nextMovie = 0;
        completedMovie = completed;
        sceneFade = fadeWorld;
        if (fadeWorld) SetMoviePhase(MoviePhase.SceneOut);
        else StartNextMovie();
        return completion.Task;
    }

    public override void _Input(InputEvent input)
    {
        if (!BlocksGameplay) return;
        var action = input switch {
            InputEventKey { Pressed: true, Keycode: Key.Escape } => NativeMovieInput.EscapeDown,
            InputEventKey { Pressed: true } => NativeMovieInput.KeyDown,
            InputEventMouseButton { Pressed: false } click when (int)click.ButtonIndex is >= 1 and <= 3 or 8 or 9
                => NativeMovieInput.MouseUp,
            InputEventJoypadButton joy when joy.ButtonIndex is JoyButton.A or JoyButton.B or JoyButton.Start or JoyButton.Back
                => NativeMovieInput.ControllerButton,
            _ => NativeMovieInput.Other,
        };
        GetViewport().SetInputAsHandled();
        if (moviePhase == MoviePhase.Playing && program[nextMovie - 1].CanSkip(action))
            EndCurrentMovie(completed: true);
    }

    public override void _Process(double delta)
    {
        loading.Advance(delta);
        UpdateMovie(delta);
        // Startup and attract movies cover the front end; cutscenes and death stay over the world.
        Layer = IsPlayingMovie ? 101 : 30;
        var active = BlocksGameplay || death;
        if (active || rendering) RenderScreens(GetViewport().GetVisibleRect().Size);
        rendering = active;
        if (BlocksGameplay && savedMouseMode is null) {
            savedMouseMode = Input.MouseMode;
            Input.MouseMode = Input.MouseModeEnum.Hidden;
        } else if (!BlocksGameplay) {
            RestoreCursor();
        }
    }

    public override void _ExitTree()
    {
        audio.StopCreditsMusic();
        reader?.Dispose();
        movieTexture?.Dispose();
        RestoreCursor();
        movieDone?.TrySetCanceled();
    }

    private void StartNextMovie()
    {
        while (nextMovie < program.Length) {
            var step = program[nextMovie++];
            try {
                reader = pack!.OpenVideo(step.Id);
                rgb = new byte[reader.Video.PixelCount * 3];
                ReadPicture(1);
                using var image = Image.CreateFromData(reader.Video.Width, reader.Video.Height, false, Image.Format.Rgb8, rgb);
                movieTexture = ImageTexture.CreateFromImage(image);
                picture.Texture = movieTexture;
                movieAudio(true);
                if (step.Music is { } track) audio.StartCreditsMusic(track);
                var clock = new NativeMovieClock(reader.Video, step.Loop);
                if (pack.OpenAudio(step.Id) is not { } wave || !audio.StartMovieStream(wave, clock))
                    clock.Start();
                mediaClock = clock;
                mediaLoop = 0;
                SetMoviePhase(MoviePhase.Playing);
                return;
            } catch (Exception error) when (IsMovieFileError(error)) {
                GD.PushWarning($"Native movie {step.Id} could not start: {error.Message}");
                CloseMovie();
            }
        }
        movieAudio(false);
        if (sceneFade) SetMoviePhase(MoviePhase.SceneIn);
        else EndProgram();
    }

    private void UpdateMovie(double delta)
    {
        if (moviePhase == MoviePhase.Idle) return;
        time += Math.Max(0, delta);
        if (moviePhase == MoviePhase.SceneOut) {
            if (NativeLoadFade.Light(time) == 256) StartNextMovie();
            return;
        }
        if (moviePhase == MoviePhase.SceneIn) {
            if (NativeLoadFade.Light(time) == 256) EndProgram();
            return;
        }

        var current = reader!;
        try {
            if (mediaClock!.Position() is not { } position) {
                EndCurrentMovie(completed: true);
                return;
            }
            if (position.Loop != mediaLoop) {
                mediaLoop = position.Loop;
                current.Rewind();
            }
            if (ReadPicture(position.Frame)) {
                using var image = Image.CreateFromData(current.Video.Width, current.Video.Height, false, Image.Format.Rgb8, rgb);
                movieTexture!.Update(image);
            }
        } catch (Exception error) when (IsMovieFileError(error)) {
            GD.PushWarning($"Native movie {program[nextMovie - 1].Id} could not continue: {error.Message}");
            EndCurrentMovie(completed: false);
        }
    }

    private bool ReadPicture(int frame)
    {
        var current = reader!;
        if (current.Position >= frame) return false;
        while (current.Position < frame) current.Advance();
        current.CopyRgb(rgb);
        return true;
    }

    private void EndCurrentMovie(bool completed)
    {
        var step = program[nextMovie - 1];
        CloseMovie();
        if (completed) completedMovie?.Invoke(step.Id);
        StartNextMovie();
    }

    private void CloseMovie()
    {
        audio.StopMovieStream();
        audio.StopCreditsMusic();
        mediaClock = null;
        picture.Texture = null;
        movieTexture?.Dispose();
        movieTexture = null;
        reader?.Dispose();
        reader = null;
    }

    private void EndProgram()
    {
        SetMoviePhase(MoviePhase.Idle);
        var completion = movieDone;
        movieDone = null;
        completedMovie = null;
        completion?.TrySetResult();
    }

    private void SetMoviePhase(MoviePhase phase) => (moviePhase, time) = (phase, 0);

    private void RenderScreens(Vector2 size)
    {
        background.Visible = moviePhase == MoviePhase.Playing || !IsPlayingMovie && loading.ShowsArt;
        cutscene.Visible = !IsPlayingMovie && loading.ShowsArt;
        picture.Visible = moviePhase == MoviePhase.Playing;
        if (cutscene.Visible) {
            if (boundCutscene != loading.Cutscene) BindCutscene(loading.Cutscene);
            var bounds = Fit(size, new Vector2(640, 480));
            cutscene.Position = bounds.Position;
            cutscene.Scale = Vector2.One * (bounds.Size.X / 640);
            progress.Size = new(loading.Progress, NativeCutscene.BarHeight);
        }
        if (picture.Visible && reader is { } current) {
            var bounds = Fit(size, new Vector2(current.Video.Width, current.Video.Height));
            picture.Position = bounds.Position;
            picture.Size = bounds.Size;
        }
        var darkness = moviePhase switch {
            MoviePhase.SceneOut => NativeLoadFade.Light(time) / 256f,
            MoviePhase.SceneIn => 1 - NativeLoadFade.Light(time) / 256f,
            MoviePhase.Playing => 0,
            _ => loading.Darkness,
        };
        cover.Visible = darkness > 0;
        if (cover.Visible) cover.Color = new(0, 0, 0, darkness);
        RenderDeath(size);
    }

    private Rect2 Fit(Vector2 viewport, Vector2 size)
    {
        var scale = Math.Min(viewport.X / size.X, viewport.Y / size.Y);
        if (Scaling == ClientScaling.Integer && scale >= 1) scale = MathF.Floor(scale);
        var display = size * scale;
        return new((viewport - display) / 2, display);
    }

    private void BindCutscene(NativeCutscene scene)
    {
        boundCutscene = scene;
        wide.Texture = ui.Frame(scene.Sheet + "w", 0);
        if (wide.Texture is { } extra) {
            wide.Size = extra.GetSize();
            wide.Position = new((640 - wide.Size.X) / 2, 0);
        }
        backdrop.Texture = ui.Frame(scene.Sheet, 0);
        backdrop.Size = new(640, 480);
        progress.Color = ui.PaletteColor(scene.Sheet + ".pal", scene.BarPaletteIndex);
        progress.Position = new(NativeCutscene.BarX, scene.BarY);
    }

    private void RenderDeath(Vector2 size)
    {
        deathText.Visible = death && !BlocksGameplay;
        restartPrompt.Visible = deathText.Visible && restartReady && Classic;
        restart.Visible = deathText.Visible && restartReady && !Classic;
        restart.Disabled = !restart.Visible;
        deathTint.Visible = deathText.Visible && fallbackRed;
        if (!deathText.Visible) return;
        if (!deathFontsSet) {
            SetDeathFonts();
            deathFontsSet = true;
        }
        if (deathTint.Visible) {
            deathTint.Position = deathWorld.Position;
            deathTint.Size = deathWorld.Size;
        }
        var center = size.Y / 2;
        deathText.Position = new(0, center - 84);
        deathText.Size = new(size.X, 42);
        restart.Position = new(Math.Max(0, (size.X - 580) / 2), center - 42);
        restart.Size = new(Math.Min(580, size.X), 42);
        restartPrompt.Position = new(0, center - 42);
        restartPrompt.Size = new(size.X, 42);
    }

    private void SetDeathFonts()
    {
        const string palette = NativeUiCatalogFormat.TownPalette;
        const string gold = "fonts/goldui.trn";
        var title = ui.Font(42, palette, gold);
        var prompt = ui.Font(30, palette, gold);
        if (title is not null) deathText.AddThemeFontOverride("font", title);
        if (prompt is not null) restart.AddThemeFontOverride("font", prompt);
        if (prompt is not null) restartPrompt.AddThemeFontOverride("font", prompt);
        restartPrompt.AddThemeFontSizeOverride("font_size", 30);
        restartPrompt.AddThemeColorOverride("font_color", prompt is null ? new Color(0.95f, 0.79f, 0.45f) : Colors.White);
        deathText.AddThemeFontSizeOverride("font_size", 42);
        restart.AddThemeFontSizeOverride("font_size", 30);
        var fallback = new Color(0.95f, 0.79f, 0.45f);
        deathText.AddThemeColorOverride("font_color", title is null ? fallback : Colors.White);
        restart.AddThemeColorOverride("font_color", prompt is null ? fallback : Colors.White);
    }

    private ColorRect FullScreenColor(Color color)
    {
        var control = new ColorRect { Color = color, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        AddChild(control);
        control.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return control;
    }

    private static TextureRect AddTexture(Node parent)
    {
        var texture = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = Control.TextureFilterEnum.Nearest, Visible = true };
        parent.AddChild(texture);
        return texture;
    }

    private void RestoreCursor()
    {
        if (savedMouseMode is not { } mode) return;
        Input.MouseMode = mode;
        savedMouseMode = null;
    }

    private static NativeMoviePack? LoadMoviePack()
    {
        var configured = System.Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configured)) return null;
        try {
            if (!PresentationAssetPath.TryNormalizeResourcePath(configured, out var resource, out var diagnostic))
                throw new InvalidDataException(diagnostic);
            return NativeMoviePack.Open(ProjectSettings.GlobalizePath(resource));
        } catch (Exception error) when (IsMovieFileError(error)) {
            GD.PushWarning($"Native movie pack unavailable: {error.Message}");
            return null;
        }
    }

    private static bool IsMovieFileError(Exception error) => error is IOException or UnauthorizedAccessException or InvalidDataException;
    private enum MoviePhase { Idle, SceneOut, Playing, SceneIn }
}
