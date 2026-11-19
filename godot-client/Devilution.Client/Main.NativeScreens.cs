using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private NativeScreenPresentation? nativeScreens;
    private NativeScreenTravel screenTravel = new();
    private NativeScreenOutcomes screenOutcomes = new();
    private Task? introMovies, endingMovies;
    private long screenModelGeneration;

    internal bool NativeScreensBlockGameplay => nativeScreens?.BlocksGameplay == true;
    internal bool ShowNativeTitleSplash => options.Splash != ClientSplash.None;

    private void InstallNativeScreens()
    {
        // Native skips fades in headless mode and suppresses movies during scripted playback.
        if (DisplayServer.GetName() == "headless"
            || !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"))
            || !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("GODEVILUTION_CLIENT_FRAME_CAPTURE")))
            return;
        nativeScreens = new NativeScreenPresentation { Name = "NativeScreens" };
        nativeScreens.Configure(Audio, SetNativeMovieAudioActive, () => RequestTownRestart());
        AddChild(nativeScreens);
        _ = PlayIntro();
    }

    /** C2's title can await the same one-shot startup playlist the ordinary launch starts. */
    internal Task PlayIntro()
    {
        if (nativeScreens is not { HasMovies: true } screens) return Task.CompletedTask;
        return introMovies ??= screens.Play(NativeMoviePrograms.Intro(options), completed: movie => {
            var preference = NativeMoviePrograms.AfterMovie(options.Intro, movie);
            if (preference != options.Intro) SetClientOptions(options with { Intro = preference });
        });
    }

    internal Task PlayMovie(NativeMovie movie, bool userCanClose = false, bool fadeWorld = false)
        => nativeScreens?.Play([new(movie, userCanClose)], fadeWorld) ?? Task.CompletedTask;

    private void ObserveNativeScreens()
    {
        if (nativeScreens is not { } screens) return;
        screens.Scaling = options.Scaling;
        if (screenModelGeneration != modelGeneration) {
            screenModelGeneration = modelGeneration;
            screenTravel = new();
            screenOutcomes = new();
            endingMovies = null;
        }
        var snapshot = model.Snapshot;
        var joining = client is not null && !sessionTransition && snapshot is null && model.LastError is null
            && (client.IsConnected || connectionTask is { IsCompleted: false });
        screens.ObserveLoad(screenTravel.Observe(snapshot, joining, client?.IsConnected == true));

        var cues = screenOutcomes.Observe(snapshot, client?.ServerGameMode ?? GameMode.Unspecified);
        var player = snapshot?.Players.FirstOrDefault();
        var tinted = world?.SetNativeDeathPalette(cues.Death, player?.LevelId is >= 13 and <= 16,
            cues.Death ? screens.DeathTranslation : default) == true;
        screens.ShowDeath(cues.Death, cues.Death ? worldFrame.GetGlobalRect() : default, tinted);
        if (cues.Death) hud?.HideLegacyRestartPrompt();

        if (!screens.HasMovies) return;
        if (snapshot?.VictoryTriggered == true) hud?.HideLegacyVictoryBanner();
        if (cues.QuestMovie)
            _ = PlayMovie(NativeMovie.Fprst3, fadeWorld: true);
        if (cues.Ending && player is not null)
            endingMovies = screens.Play(NativeMoviePrograms.Ending(player.CharacterClassId));
        if (endingMovies?.IsCompletedSuccessfully == true && client?.PendingCommandCount == 0) {
            endingMovies = null;
            BeginReturnToSessionMenu();
        }
    }
}
