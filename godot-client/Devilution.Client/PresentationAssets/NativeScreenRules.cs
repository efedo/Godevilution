using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal enum NativeLoadKind { Start, Next, Previous, TownWarp, TownWarpUp, RestartTown, Portal, SetLevel, ReturnFromSet }
internal readonly record struct NativeLoadRoute(NativeLoadKind Kind, uint Source, uint Destination)
{
    // AuthoritativeSetLevelMapCatalog runtime IDs use two variants per native set-level ID.
    private const uint SetLevelBase = 0x80000000;
    internal static int SetLevelId(uint level) => level >= SetLevelBase && level <= SetLevelBase + 17
        ? (int)((level - SetLevelBase) / 2) : 0;

    public static NativeLoadRoute ForStairs(uint source, uint destination)
    {
        var kind = SetLevelId(destination) != 0 ? NativeLoadKind.SetLevel
            : SetLevelId(source) != 0 ? NativeLoadKind.ReturnFromSet
            : source == 0 && destination > 1 ? NativeLoadKind.TownWarp
            : destination == 0 && source > 1 ? NativeLoadKind.TownWarpUp
            : destination > source ? NativeLoadKind.Next : NativeLoadKind.Previous;
        return new(kind, source, destination);
    }

    public static NativeLoadRoute Start => new(NativeLoadKind.Start, 0, 0);
}

internal readonly record struct NativeCutscene(string Art, int BarY, int BarPaletteIndex)
{
    public const int BarX = 53, BarHeight = 22, MaxProgress = 534, ProgressStep = 23;
    public string Sheet => "gendata/" + Art;

    // load_screens.cpp PickCutscene and LoadCutsceneBackground.
    public static NativeCutscene Select(NativeLoadRoute route)
    {
        var set = NativeLoadRoute.SetLevelId(route.Kind == NativeLoadKind.SetLevel ? route.Destination : route.Source);
        return route.Kind switch {
            NativeLoadKind.Start => Bottom("cutstart"),
            NativeLoadKind.RestartTown => Bottom("cuttt"),
            NativeLoadKind.Portal => Bottom("cutportl"),
            NativeLoadKind.SetLevel or NativeLoadKind.ReturnFromSet => set switch {
                2 => Top("cut2", 254), // Chamber of Bone
                5 => Bottom("cutportr"), // Vile Betrayer
                >= 6 when route.Kind == NativeLoadKind.ReturnFromSet => Bottom("cuttt"),
                7 or 8 => Bottom("cut4"), // Arena Hell and Circle of Life
                _ => Top("cutl1d", 138),
            },
            NativeLoadKind.Next when route.Destination == 1 => Bottom("cuttt"),
            NativeLoadKind.Next when route.Destination == 16 => Bottom("cutgate"),
            _ => route.Destination switch {
                0 => Bottom("cuttt"),
                <= 4 => Top("cutl1d", 138),
                <= 8 => Top("cut2", 254),
                <= 12 => Bottom("cut3"),
                <= 16 => Bottom("cut4"),
                _ => Top("cutl1d", 138),
            },
        };
    }

    private static NativeCutscene Bottom(string id) => new(id, 421, 43);
    private static NativeCutscene Top(string id, int index) => new(id, 37, index);
}

internal enum NativeMovieInput { KeyDown, EscapeDown, MouseUp, ControllerButton, Other }

internal readonly record struct NativeMovieStep(NativeMovie Id, bool UserCanClose = false, bool Loop = false)
{
    // monsters.cpp DoEnding plays Catacombs music over the looped credits.
    public NativeMusicTrack? Music => Id == NativeMovie.Loopdend ? NativeMusicTrack.Catacombs : null;

    // movie.cpp: most movies require Escape. Skippable movies also accept keydown and button release.
    public bool CanSkip(NativeMovieInput input)
        => input == NativeMovieInput.EscapeDown
            || UserCanClose && input is NativeMovieInput.KeyDown or NativeMovieInput.MouseUp or NativeMovieInput.ControllerButton;
}

internal static class NativeMoviePrograms
{
    // DiabloSplash: the logo belongs to Splash, and Once is consumed after a played/skipped Diablo intro.
    public static NativeMovieStep[] Intro(ClientOptions options)
    {
        var steps = new List<NativeMovieStep>(2);
        if (options.Splash == ClientSplash.LogoAndTitle) steps.Add(new(NativeMovie.Logo, UserCanClose: true));
        if (options.Intro != ClientIntro.Off) steps.Add(new(NativeMovie.Diablo1, UserCanClose: true));
        return steps.ToArray();
    }

    // The mainmenu.cpp attract call is independent of the startup setting.
    public static NativeMovieStep Attract { get; } = new(NativeMovie.Diablo1, UserCanClose: true);

    public static ClientIntro AfterMovie(ClientIntro intro, NativeMovie movie)
        => intro == ClientIntro.Once && movie == NativeMovie.Diablo1 ? ClientIntro.Off : intro;

    // monsters.cpp DoEnding chooses a class movie, the ending, then the skippable credits loop.
    public static NativeMovieStep[] Ending(uint characterClass) => [
        new(characterClass switch { 0 or 5 => NativeMovie.Diabvic2, 2 or 3 => NativeMovie.Diabvic1, _ => NativeMovie.Diabvic3 }),
        new(NativeMovie.Diabend),
        new(NativeMovie.Loopdend, UserCanClose: true, Loop: true),
    ];
}

internal enum NativeLoadPhase { Idle, SceneOut, CutsceneIn, Wait, CutsceneOut, SceneIn }

internal sealed class NativeLoadFade
{
    // palette.cpp PaletteFadeIn/Out at speed 8: floor(8 * 3 * elapsedMs / 50), clamped at 256.
    public const double FadeSeconds = 0.534;
    public static int Light(double seconds) => Math.Clamp((int)(Math.Clamp(seconds, 0, FadeSeconds) * 1000) * 24 / 50, 0, 256);

    private double elapsed;
    private bool complete;
    private NativeLoadRoute? pending;
    public NativeLoadPhase Phase { get; private set; }
    public NativeCutscene Cutscene { get; private set; }
    public bool ShowsArt => Phase is NativeLoadPhase.CutsceneIn or NativeLoadPhase.Wait or NativeLoadPhase.CutsceneOut;
    public int Progress { get; private set; }
    public float Darkness => Phase switch {
        NativeLoadPhase.SceneOut or NativeLoadPhase.CutsceneOut => Light(elapsed) / 256f,
        NativeLoadPhase.SceneIn or NativeLoadPhase.CutsceneIn => 1 - Light(elapsed) / 256f,
        _ => 0,
    };

    public void Observe(NativeLoadObservation observation)
    {
        if (observation.Admitted is { } arrival) {
            if (pending is { } prior && NativeCutscene.Select(prior) == NativeCutscene.Select(arrival))
                Admit();
            else
                Start(arrival, alreadyAdmitted: true);
            pending = null;
        } else if (observation.Pending is { } next) {
            if (pending != next) Start(next, alreadyAdmitted: false);
            pending = next;
            if (observation.Acknowledged) Acknowledge();
        } else if (pending is not null) {
            Cancel();
            pending = null;
        }
    }

    public void Start(NativeLoadRoute route, bool alreadyAdmitted)
    {
        Cutscene = NativeCutscene.Select(route);
        complete = alreadyAdmitted;
        Progress = complete ? NativeCutscene.MaxProgress : NativeCutscene.ProgressStep;
        SetPhase(alreadyAdmitted ? NativeLoadPhase.CutsceneIn : NativeLoadPhase.SceneOut);
    }

    public void Acknowledge()
    {
        if (!complete) Progress = 4 * NativeCutscene.ProgressStep;
    }

    public void Admit()
    {
        complete = true;
        Progress = NativeCutscene.MaxProgress;
        // Native loads the destination after PaletteFadeOut. A fast admission must
        // reach that same opaque boundary before the destination can be drawn.
        if (Phase == NativeLoadPhase.SceneOut) SetPhase(NativeLoadPhase.CutsceneIn);
    }

    public void Cancel()
    {
        if (complete || Phase == NativeLoadPhase.Idle) return;
        complete = true;
        if (Phase == NativeLoadPhase.SceneOut) {
            var faded = elapsed;
            SetPhase(NativeLoadPhase.SceneIn);
            elapsed = Math.Max(0, FadeSeconds - faded);
        }
    }

    public void Advance(double seconds)
    {
        if (Phase == NativeLoadPhase.Idle) return;
        elapsed = Math.Min(FadeSeconds, elapsed + Math.Max(0, seconds));
        if (Phase == NativeLoadPhase.Wait) {
            if (complete) SetPhase(NativeLoadPhase.CutsceneOut);
            return;
        }
        if (Light(elapsed) != 256) return;
        SetPhase(Phase switch {
            NativeLoadPhase.SceneOut => NativeLoadPhase.CutsceneIn,
            NativeLoadPhase.CutsceneIn => NativeLoadPhase.Wait,
            NativeLoadPhase.CutsceneOut => NativeLoadPhase.SceneIn,
            NativeLoadPhase.SceneIn => NativeLoadPhase.Idle,
            _ => Phase,
        });
    }

    private void SetPhase(NativeLoadPhase phase) => (Phase, elapsed) = (phase, 0);
}

internal readonly record struct NativeScreenCues(bool Death, bool Ending);

internal sealed class NativeBetrayerMovieCue
{
    internal const int GreetingMessageId = 35;
    private const uint LazarusUniqueType = 4;

    private enum Phase { Outside, AwaitingMovie, Movie }
    private Phase previousPhase;
    private ulong previousTick;
    private long connectionEpoch;
    private bool pending;

    public ulong? ObservedTick { get; private set; }

    public void Observe(Snapshot snapshot, GameMode mode, long epoch)
    {
        var sameTimeline = (epoch == 0 || epoch == connectionEpoch) && snapshot.Tick >= previousTick;
        if (epoch != 0) connectionEpoch = epoch;
        var phase = GetPhase(snapshot, mode);
        if (!sameTimeline || phase != Phase.Movie) pending = false;
        if (sameTimeline && snapshot.Tick > previousTick && previousPhase == Phase.AwaitingMovie
            && phase == Phase.Movie && ObservedTick is null) {
            ObservedTick = snapshot.Tick;
            pending = true;
        }
        previousPhase = phase;
        previousTick = snapshot.Tick;
    }

    public bool TryTake()
    {
        if (!pending) return false;
        pending = false;
        return true;
    }

    public static bool PrecedesGreeting(ulong? movieTick, ulong? greetingTick)
        => movieTick is { } movie && greetingTick is { } greeting && movie < greeting;

    // LazarusAi starts the SP movie on entry to stage 5. Once he speaks, the
    // stage stays at 5 but his dialogue state changes from Inquiring to Talking.
    private static Phase GetPhase(Snapshot snapshot, GameMode mode)
    {
        const uint lair = NativeSetLevelPresentation.BetrayerLevelId;
        if (mode != GameMode.SinglePlayer
            || snapshot.Players.FirstOrDefault() is not { LevelId: lair, Life: > 0 }
            || !snapshot.LevelGeometry.Any(level => level.LevelId == lair && level.NativeSetLevel is not null)
            || snapshot.Quests.FirstOrDefault(quest => quest.QuestId == NativeSetLevelPresentation.BetrayerQuestId)
                is not { Initial: false, Unavailable: false, Completed: false } quest)
            return Phase.Outside;
        if (quest.Variable1 is 3 or 4) return Phase.AwaitingMovie;
        return quest.Variable1 == 5 && snapshot.Monsters.Any(actor => actor is {
            LevelId: lair, Alive: true, HasNativeUniqueType: true, NativeUniqueType: LazarusUniqueType,
            DialogueMessageId: GreetingMessageId, DialogueState: MonsterDialogueState.Inquiring,
        }) ? Phase.Movie : Phase.Outside;
    }
}

internal sealed class NativeScreenOutcomes
{
    private bool initialized, sawVictory, endingIssued;
    private ulong? victoryTick, lastDeathFrame;
    private ulong lastDeathObservationTick;
    private bool sawLivingPlayer;

    public void ObserveDeath(Snapshot? snapshot)
    {
        if (snapshot?.Players.FirstOrDefault() is not { } player) return;
        if (snapshot.Tick < lastDeathObservationTick) {
            // A recovery can restore an older dead snapshot with no active death cursor.
            sawLivingPlayer = false;
            lastDeathFrame = null;
        }
        lastDeathObservationTick = snapshot.Tick;
        if (player.Life > 0) {
            sawLivingPlayer = true;
            lastDeathFrame = null;
        } else if (player.CurrentAction is { Kind: PlayerActionKind.Death, EndTick: > 0 } animation) {
            lastDeathFrame = animation.EndTick - 1;
        } else if (sawLivingPlayer && AuthoritativeDeathRecoveryRules.CanRequestTownRestart(player)) {
            // Older peers can omit the cursor. Start the wait when they first publish settled death.
            lastDeathFrame ??= snapshot.Tick;
        }
    }

    // players.cpp DoDeath raises MyPlayerIsDead on tick 30 of the last frame.
    public bool CanRestart(Snapshot? snapshot)
        => snapshot is not null && AuthoritativeDeathRecoveryRules.CanRequestTownRestart(snapshot.Players.FirstOrDefault())
            && (lastDeathFrame is not { } frame || snapshot.Tick >= frame && snapshot.Tick - frame >= 30);

    public void ObserveConnectionBaseline(Snapshot snapshot)
    {
        initialized = true;
        sawVictory = snapshot.VictoryTriggered;
        if (!sawVictory) {
            victoryTick = null;
            endingIssued = false;
        } else if (!endingIssued && snapshot.NativeDiabloEndingTick > snapshot.Tick
            && snapshot.Players.FirstOrDefault()?.LevelId == NativeDiabloPresentation.Level) {
            // An in-progress death is still live, even if its first tick was missed.
            victoryTick ??= snapshot.Tick;
        }
    }

    public NativeScreenCues Observe(Snapshot? snapshot)
    {
        if (snapshot is null || snapshot.Players.Count == 0) return default;
        if (snapshot.VictoryTriggered && !sawVictory) {
            sawVictory = true;
            if (initialized && (snapshot.NativeDiabloEndingTick == 0 || snapshot.Players[0].LevelId == NativeDiabloPresentation.Level))
                victoryTick = snapshot.Tick;
        }
        initialized = true;
        var ending = victoryTick is { } won && (snapshot.NativeDiabloEndingTick is > 0
            ? snapshot.Tick >= snapshot.NativeDiabloEndingTick
            : snapshot.Tick >= won && snapshot.Tick - won >= Devilution.Protocol.AuthoritativeNativeDiabloVictoryState.DeathUpdates);
        if (ending) {
            victoryTick = null;
            endingIssued = true;
        }
        ObserveDeath(snapshot);
        return new(CanRestart(snapshot), ending);
    }

    // control_panel.cpp RedBack leaves the cycling Hell colors alone.
    public static byte DeathIndex(int index, bool hell, ReadOnlySpan<byte> pause)
        => hell && index < 32 ? (byte)index : pause[index];
}
