using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private NativeScreenPresentation? nativeScreens;
    private NativeScreenTravel screenTravel = new();
    private NativeScreenOutcomes screenOutcomes = new();
    private Task? introMovies, endingMovies, betrayerMovie;
    private NativeBetrayerMovieCue betrayerMovieCue = new();
    private NativeEndingSequence ending = new();
    internal NativeMovieStep[]? ObservedDiabloEnding { get; private set; }

    // The windowed Diablo fight shows the ending movies only, so loads and deaths behave as in the headless run.
    private static bool DiabloAcceptance
        => System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_QUEST_STAGE") == "Diablo"
            && System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE") is
                "NativeQuestJourney" or "NativeQuestResume";

    private static string? DiabloAcceptanceMenuOwner => DiabloAcceptance
        ? System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_DIABLO_OWNER") : null;
    private long screenModelGeneration, screenConnectionEpoch;

    internal bool NativeScreensBlockGameplay => nativeScreens?.BlocksGameplay == true
        || nativeScreens is not null && model.Snapshot is { NativeDiabloEndingTick: > 0, Players.Count: > 0 } victory
            && victory.Players[0].LevelId == NativeDiabloPresentation.Level && victory.Tick < victory.NativeDiabloEndingTick;
    internal bool ShowNativeTitleSplash => options.Splash != ClientSplash.None;
    internal ClientIntro ObservedIntroOption => options.Intro;
    internal ulong? ObservedBetrayerMovieCueTick => betrayerMovieCue.ObservedTick;

    internal ulong? ObservedBetrayerGreetingTickSince(ulong eventSequence)
    {
        var start = model.RecentEventsStartSequence;
        for (var sequence = Math.Max(start, eventSequence); sequence < model.RecentEventsEndSequence; sequence++) {
            var index = (int)(sequence - start);
            if (model.RecentEvents[index].Dialogue is {
                QuestId: NativeSetLevelPresentation.BetrayerQuestId, MessageId: NativeBetrayerMovieCue.GreetingMessageId,
            })
                return model.RecentEventAudioAt(index).Tick;
        }
        return null;
    }

    private void InstallNativeScreens()
    {
        // Gameplay acceptance suppresses these screens; the windowed presentation run exercises them.
        var phase = System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE");
        if (DisplayServer.GetName() == "headless"
            || (!string.IsNullOrWhiteSpace(phase) && phase != Acceptance.PresentationCaptureEvidence.Phase
                && phase != Acceptance.ClassicCapturePlan.Phase && !DiabloAcceptance)
            || !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("GODEVILUTION_CLIENT_FRAME_CAPTURE")))
            return;
        nativeScreens = new NativeScreenPresentation { Name = "NativeScreens" };
        nativeScreens.Configure(Audio, SetNativeMovieAudioActive, () => RequestTownRestart());
        AddChild(nativeScreens);
    }

    /** One startup playlist per launch; attract playback is independent of Intro Once. */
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

    private void ResetNativeScreensForSession()
    {
        if (screenModelGeneration == modelGeneration) return;
        screenModelGeneration = modelGeneration;
        screenConnectionEpoch = 0;
        screenTravel = new();
        screenOutcomes = new();
        betrayerMovieCue = new();
        betrayerMovie = null;
        endingMovies = null;
        ending = new();
        ObservedDiabloEnding = null;
    }

    private void ObserveNativeScreenTravel()
    {
        if (nativeScreens is not { } screens || DiabloAcceptance) return;
        ResetNativeScreensForSession();
        var snapshot = model.Snapshot;
        var joining = client is not null && !sessionTransition && snapshot is null && model.LastError is null
            && (client.IsConnected || connectionTask is { IsCompleted: false });
        // Run before WorldPresentation applies the admitted destination on this frame.
        screens.ObserveLoad(screenTravel.Observe(snapshot, joining, client?.IsConnected == true));
    }

    partial void ObserveNativeScreenSnapshot(Snapshot snapshot, long connectionAttemptEpoch)
    {
        ResetNativeScreensForSession();
        // The cue is observed on admission even when headless has no movie view.
        betrayerMovieCue.Observe(snapshot, client?.ServerIdentity?.GameMode ?? GameMode.Unspecified, connectionAttemptEpoch);
        if (nativeScreens is null && !DiabloAcceptance) return;
        if (connectionAttemptEpoch != 0 && connectionAttemptEpoch != screenConnectionEpoch) {
            // The first admitted snapshot may restore victory missed during a disconnect.
            screenConnectionEpoch = connectionAttemptEpoch;
            screenOutcomes.ObserveConnectionBaseline(snapshot);
            if (!snapshot.VictoryTriggered) {
                ending = new();
                endingMovies = null;
            }
        }
        screenOutcomes.ObserveDeath(snapshot);
    }

    // diablo_pause_game: PauseMode 0 or 2. Opening the game menu clears it (gmenu_set_items).
    private bool nativePauseMode;

    private bool classicDeathMenuOpened;
    private bool LocalPlayerIsDead => model.Snapshot?.Players.FirstOrDefault() is { Life: 0 };

    private bool CanRequestTownRestart()
        => client?.IsConnected == true && (nativeScreens is null || DiabloAcceptance
            ? AuthoritativeDeathRecoveryRules.CanRequestTownRestart(model.Snapshot?.Players.FirstOrDefault())
            : !nativeScreens.BlocksGameplay && screenOutcomes.CanRestart(model.Snapshot));

    private void ObserveNativeScreens()
    {
        var screens = nativeScreens;
        var acceptance = DiabloAcceptance;
        if (screens is null && !acceptance) return;
        ResetNativeScreensForSession();
        var snapshot = model.Snapshot;
        var cues = screenOutcomes.Observe(snapshot);
        var player = snapshot?.Players.FirstOrDefault();
        if (screens is not null) screens.Scaling = options.Scaling;
        if (screens is not null && !acceptance) {
            screens.Classic = ClassicInterface;
            // RedBack: death, or gmenu_draw_pause outside town.
            var red = cues.Death || nativePauseMode && player is { LevelId: > 0 };
            var tinted = world?.SetNativeDeathPalette(red, player?.LevelId is >= 13 and <= 16,
                red ? screens.DeathTranslation : default) == true;
            screens.ShowDeath(cues.Death, CanRequestTownRestart(), cues.Death ? worldFrame.GetGlobalRect() : default, tinted);
            hud?.HideLegacyRestartPrompt();
            OpenClassicDeathMenu(cues.Death);

            // Without the movie pack the Classic ending still saves and goes to the main menu, as play_movie skips a
            // missing file; Debug keeps its victory banner.
            if (!screens.HasMovies && !ClassicInterface) return;
            if (client?.IsConnected == true && screens.HasMovies && !screens.IsPlayingMovie && betrayerMovieCue.TryTake())
                betrayerMovie = PlayMovie(NativeMovie.Fprst3, fadeWorld: true);
        }

        ending.Observe(cues.Ending);
        if (ending.Pending && player is not null && screens?.IsPlayingMovie != true && !menuBusy && !sessionTransition
            && client is { IsConnected: true, PendingCommandCount: 0 } active && ending.CanPrepare(DateTimeOffset.UtcNow)) {
            var now = DateTimeOffset.UtcNow;
            var nativeVictory = snapshot!.NativeDiabloEndingTick > 0;
            RunMenuOperation(async () => {
                var program = await ending.PrepareAsync(player.CharacterClassId, async () => {
                    if (!nativeVictory) return;
                    if (active.ServerGameMode == GameMode.Multiplayer) {
                        await PrepareMultiplayerEndingAsync(active);
                    } else if (active.CanSaveGame) {
                        if (!active.SessionPaused) await ApplyMenuOperationAsync(SessionMenuOperation.Pause);
                        await ApplyMenuOperationAsync(SessionMenuOperation.SaveGame);
                        if (acceptance) await ApplyMenuOperationAsync(SessionMenuOperation.Resume);
                    } else if (acceptance) {
                        throw new InvalidOperationException("The Diablo acceptance host did not offer a victory archive.");
                    }
                }, now);
                if (screens is not null) StartNativeEnding(screens, program);
                if (acceptance) ObservedDiabloEnding = program;
            });
        }
        if (endingMovies is null) return;
        hud?.HideLegacyVictoryBanner();
        if (endingMovies.IsCompletedSuccessfully && !menuBusy && !sessionTransition
            && (client?.PendingCommandCount ?? 0) == 0) {
            endingMovies = null;
            // The acceptance host has no menu to return to; the run still reads its checkpoint.
            if (!acceptance) RunMenuOperation(ExitCurrentGameAsync);
        }
    }

    /** The original opens the single player game menu once the death delay ends; Save Game is greyed there. */
    private void OpenClassicDeathMenu(bool dead)
    {
        if (!dead) {
            classicDeathMenuOpened = false;
            return;
        }
        if (classicDeathMenuOpened || !ClassicInterface || client?.ServerGameMode != GameMode.SinglePlayer
            || !CanRequestTownRestart() || menuBusy || menuFlow.InGameMenu)
            return;
        classicDeathMenuOpened = true;
        OpenGameMenu();
    }

    /** DoEnding, then the end of StartGame: the main menu follows once the movies are over or could not be played. */
    private void StartNativeEnding(NativeScreenPresentation screens, NativeMovieStep[] program)
        => endingMovies = screens.Play(program);
}
