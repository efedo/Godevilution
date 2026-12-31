using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Godot
{
    public readonly record struct Rect2(float X, float Y, float Width, float Height)
    {
        public Vector2 Position => new(X, Y);
        public Vector2 Size => new(Width, Height);
    }
    public static class DisplayServer
    {
        public static string GetName() => "headless";
    }
}

namespace Devilution.Client
{
    // Admission, screen dispatch and session exit are the production methods.
    // This view stands in for completion and controls from the Godot canvas.
    internal sealed class NativeScreenPresentation
    {
        private TaskCompletionSource? playing;
        private Action<NativeMovie>? onCompleted;
        public string Name { get; set; } = "";
        public ClientScaling Scaling { get; set; }
        public bool Classic { get; set; }
        public ReadOnlyMemory<byte> DeathTranslation => default;
        public bool HasMovies { get; set; } = true;
        public bool IsPlayingMovie => playing is not null;
        public bool BlocksGameplay => IsPlayingMovie;
        public bool RestartReady { get; private set; }
        public NativeMovieStep[] Program { get; private set; } = [];
        public Action RestartPressed { get; private set; } = null!;
        public void Configure(NativeAudioMixer mixer, Action<bool> movieAudio, Action restart) => RestartPressed = restart;
        public void ObserveLoad(NativeLoadObservation load) { }
        public void ShowDeath(bool visible, bool ready, Godot.Rect2 bounds, bool tinted) => RestartReady = visible && ready;
        public Task Play(NativeMovieStep[] steps, bool fadeWorld = false, Action<NativeMovie>? completed = null)
        {
            Program = steps;
            onCompleted = completed;
            return steps.Length == 0 || !HasMovies ? Task.CompletedTask : (playing = new()).Task;
        }

        public void CompleteMovie()
        {
            var complete = playing!;
            playing = null;
            foreach (var step in Program) onCompleted?.Invoke(step.Id);
            complete.SetResult();
        }
    }

    public partial class Main
    {
        private ClientOptions options = new();
        private readonly NativeAudioMixer Audio = new();
        private readonly ScreenBounds worldFrame = new();
        private object? sessionMenus;
        private bool menuBusy;
        private LocalMenuHero? activeMenuHero;
        private LocalHeroRoster? heroRoster = null;
        private IAsyncDisposable? ownedMenuHost;
        private IDisposable? heroLease;
        internal Task? ScreenMenuOperation { get; private set; }
        internal Func<Task>? RestartConfirmation { get; private set; }
        internal Command? ScreenCommand { get; private set; }
        internal bool LegacyVictoryHidden => hud.VictoryHidden;
        internal bool LegacyRestartHidden => hud.RestartHidden;
        internal bool HasOwnedHero => activeMenuHero is not null;
        internal bool ClassicInterface { get; set; }
        private readonly SessionMenuFlow menuFlow = new();
        internal int GameMenuOpens { get; private set; }
        private void OpenGameMenu(bool optionsFirst = false) => GameMenuOpens++;

        internal NativeScreenPresentation AttachNativeScreens(ClientOptions? preferences = null)
        {
            options = preferences ?? new();
            sessionMenus = new();
            nativeScreens = new();
            nativeScreens.Configure(Audio, SetNativeMovieAudioActive, () => RequestTownRestart());
            return nativeScreens;
        }

        internal void AttachRosterOwnership(IAsyncDisposable host, LocalMenuHero hero, IDisposable lease)
            => (ownedMenuHost, activeMenuHero, heroLease) = (host, hero, lease);
        internal void ObserveNativeFrame() => ObserveNativeScreens();
        internal bool AttemptDeathEscape() => ConfirmTownRestart();
        internal void ReadySpell(AuthoritativeSpellSource source) => ReadySpellSource(source, armLeftClick: false);
        internal void ClearReadiedSpellFromPanel() => ClearReadiedSpell();
        internal AuthoritativeSpellSource? ReadiedSpell(IReadOnlyList<AuthoritativeSpellSource> sources) => SelectedSpellSource(sources);
        internal bool AttemptLegacyRestart() => ConfirmTownRestart();

        private void SetNativeMovieAudioActive(bool active) { }
        private void SetClientOptions(ClientOptions value) => options = value;
        private static void AddChild(NativeScreenPresentation view) { }
        private void RunMenuOperation(Func<Task> operation) => ScreenMenuOperation = operation();
        private static Task ApplyMenuOperationAsync(SessionMenuOperation operation) => Task.CompletedTask;
        private void ConfirmMenuAction(SessionMenuConfirmation action, string title, string message, Func<Task> execute)
            => RestartConfirmation = execute;
        private ulong Queue(Command command)
        {
            ScreenCommand = command;
            ObserveQueuedAction(command);
            SpellTest?.Sent.Add(command);
            return ++queuedSequence;
        }
        private ulong queuedSequence;

        private sealed class ScreenBounds { public Godot.Rect2 GetGlobalRect() => default; }
        private sealed partial class HeadlessHud
        {
            public bool VictoryHidden { get; private set; }
            public bool RestartHidden { get; private set; }
            public void HideLegacyVictoryBanner() => VictoryHidden = true;
            public void HideLegacyRestartPrompt() => RestartHidden = true;
        }
    }
}
