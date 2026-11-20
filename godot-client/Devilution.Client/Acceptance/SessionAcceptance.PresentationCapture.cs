using System.Diagnostics;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;
using IOPath = System.IO.Path;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    internal const string PresentationCapturePhase = PresentationCaptureEvidence.Phase;
    private sealed record PresentationStep(string Name, string Screenshot, uint? Level, ulong? Tick,
        Dictionary<string, int> Audio);

    private async Task RunPresentationCaptureAsync(string directory)
    {
        Main? main = null;
        NativeAudioMixer? mixer = null;
        AuthoritativeServerIdentity? identity = null;
        PlayerSnapshot? hero = null;
        DialogueEvent? narration = null;
        PresentationCaptureDeath? death = null;
        var steps = new List<PresentationStep>();
        var audio = new Dictionary<string, (AudioStreamPlayer Output, PresentationCaptureEvidence.Playback Counter)>();
        var current = "initialize";
        var exited = false;
        void SampleAudio()
        {
            foreach (var (name, (stream, counter)) in audio) {
                var audible = stream.Playing && !AudioServer.IsBusMute(AudioServer.GetBusIndex(stream.Bus));
                if (name == "MovieAudio") {
                    var playback = mixer!.ObserveMoviePlayback();
                    counter.Observe(audible && playback.HasValue, playback?.DecodedSeconds ?? 0, playback?.OutputGeneration ?? 0);
                } else {
                    counter.Observe(audible, stream.GetPlaybackPosition());
                }
            }
        }
        Dictionary<string, int> Audio() => audio.ToDictionary(pair => pair.Key, pair => pair.Value.Counter.AdvancingSamples);
        async Task Save(string step) => await SaveFrame(step, requireMoviePicture: false);

        async Task SaveFrame(string step, bool requireMoviePicture)
        {
            var filename = $"{steps.Count + 1:00}-{step}.png";
            await Capture(IOPath.Combine(directory, filename), requireMoviePicture);
            var snapshot = main!.ObservedSnapshot;
            steps.Add(new(step, filename, snapshot?.Players.FirstOrDefault()?.LevelId, snapshot?.Tick, Audio()));
            GD.Print($"Presentation capture: {step}");
        }
        void Summary(string? failure) => WriteEvidence(directory, "presentationcapture.json", new {
            Passed = failure is null && exited, ExitedToMenu = exited, CurrentStep = current, Failure = failure,
            Mode = identity?.GameMode.ToString(), ContentHash = identity?.ContentManifestHash,
            RulesetHash = identity?.RulesetIdentityHash, EntityId = hero?.EntityId, Hero = hero?.CharacterName,
            Visible = DisplayServer.GetName() != "headless", Steps = steps, Audio = Audio(),
            Dialogue = narration is null ? null : new { narration.QuestId, narration.MessageId },
            DeathLifeSamples = death?.Samples,
            AudioUnits = "Render-frame observations of progressing unmuted mixer playback, excluding movie padding",
        });

        try {
            Require(DisplayServer.GetName() != "headless", "Presentation capture requires a normal window.");
            main = GD.Load<PackedScene>("res://Main.tscn").Instantiate<Main>();
            AddChild(main);
            var screens = main.GetNode<NativeScreenPresentation>("NativeScreens");
            var menus = main.GetNode<SessionMenuPresentation>("SessionMenus");
            var overlays = main.GetChildren().OfType<NativeMenuScreenPresentation>().Single();
            mixer = main.GetNode<NativeAudioMixer>("NativeAudio");
            foreach (var name in new[] { "Music", "Effects", "Speech", "MovieAudio" })
                audio.Add(name, (mixer.GetNode<AudioStreamPlayer>(name), new()));
            GetTree().ProcessFrame += SampleAudio;

            current = "intro";
            Require(main.ObservedIntroOption == ClientIntro.Once, "The isolated capture must start with Intro Once.");
            await CaptureMovieAsync(NativeMovie.Logo, "logo");
            await CaptureMovieAsync(NativeMovie.Diablo1, "intro");
            async Task CaptureMovieAsync(NativeMovie movie, string step)
            {
                await Until(() => screens.ObservedMovie == movie, $"The native {step} movie did not start.", 10);
                var playback = audio["MovieAudio"].Counter;
                var audioStart = playback.AdvancingSeconds;
                await Until(() => screens.ObservedMovie == movie && PresentationCaptureEvidence.CanCaptureMovie(
                    screens.ObservedMovieHasPicture, audioStart, playback),
                    $"The native {step} movie did not produce a visible frame with sustained audio.", 10);
                await SaveFrame(step, requireMoviePicture: true);
                await PressAcceptanceKey(Key.Escape);
            }
            await Until(() => overlays.Visible && overlays.CanDrawTitle() && main.ObservedIntroOption == ClientIntro.Off,
                "The native title did not follow the Intro Once movie.", 10);
            await Save("title");
            await PressAcceptanceKey(Key.Enter);
            await Until(() => !overlays.Visible && menus.AtMain, "The title did not yield to the main menu.", 15);
            await Save("main-menu");

            current = "create-hero";
            await ClickPresentationButton(menus, "Single Player");
            await ClickPresentationButton(menus, "New Hero");
            var nameField = PresentationNodes<LineEdit>(menus).Single(field => field.IsVisibleInTree());
            nameField.Text = "CaptureHero";
            await Save("hero-create");
            await ClickPresentationButton(menus, "Create Hero");
            await ClickPresentationButton(menus, "New Game");
            await Until(() => main.TransportConnected && main.ObservedSnapshot?.Players is { Count: 1 } players
                    && players[0] is { LevelId: 0, CharacterName: "CaptureHero" }
                    && !screens.BlocksGameplay && IsNativeSceneViewportActive(main, 0),
                "The roster did not admit a new Town hero with native art.", 60);
            identity = main.ObservedIdentity;
            hero = main.ObservedSnapshot!.Players[0].Clone();
            Require(identity?.GameMode == GameMode.SinglePlayer && hero.CharacterLevel == 1,
                "The capture did not create a fresh single-player hero.");
            var town = new TownCaptureRoute(main.ObservedSnapshot!);

            current = "town-hud";
            await Until(() => audio["Music"].Counter.AdvancingSamples > 0
                    && main.FindChild("NativeControlPanel", true, false) is Control panel && panel.IsVisibleInTree()
                    && main.FindChild("CombatBeltQuickUse", true, false) is Control belt && belt.IsVisibleInTree(),
                "The native Town HUD, belt or music did not become active.", 10);
            await Save("town-hud-belt");
            await CapturePanelAsync(main, "Character", "NativeCharacterSheet", "character", Save);
            await CapturePanelAsync(main, "Inventory", "NativeInventorySheet", "inventory", Save);
            await CapturePanelAsync(main, "Spellbook", "NativeSpellbook", "spellbook", Save);
            await CapturePanelAsync(main, "Automap", "NativeAutomap", "town-automap", Save);

            current = "town-store";
            var sections = (TabContainer)main.FindChild("HudSections", true, false);
            var smith = main.ObservedSnapshot!.NativeTownResidents.Single(resident => resident.TownerId == 0);
            await ApproachPresentationResident(main, town, smith);
            await ClickNativeTownResidentAsync(main, smith);
            await Save("store-dialogue");
            await ClickPresentationControl(main, "NativeStoreBuy");
            await Until(() => main.ObservedSnapshot?.ActiveStore?.StoreId == 1
                && main.FindChild("NativeStoreItems", true, false) is ItemList { ItemCount: > 0 } list && list.IsVisibleInTree(),
                "Griswold's native list did not receive its stock.", 10);
            await Save("store-stock");
            await ClickPresentationControl(main, "NativeStoreLeave");
            await Until(() => main.ObservedSnapshot?.ActiveStore is null && Settled(main), "The shop did not close.", 10);
            if (sections.IsVisibleInTree()) await ClickPresentationControl(main, "NativeMenuButton");

            current = "quest-text";
            // A normal greeting is voice-only. Capture the actual scrolling text through Cain's Talk menu.
            var cain = main.ObservedSnapshot!.NativeTownResidents.Single(resident => resident.TownerId == 4);
            await ApproachPresentationResident(main, town, cain);
            var questId = AuthoritativeQuestTownerInteractionSelector.SelectAt(main.ObservedSnapshot,
                cain.PositionX, cain.PositionY)?.QuestId ?? 0;
            var hud = main.GetChildren().OfType<HudPresentation>().Single();
            var evidenceCursor = main.ObservedRecentEventSequenceEnd;
            var speechStart = audio["Speech"].Counter.AdvancingSamples;
            if (questId == 0) {
                await ClickNativeTownResidentAsync(main, cain);
                await ClickPresentationControl(main, "NativeStoreTalk");
                speechStart = audio["Speech"].Counter.AdvancingSamples;
                await ClickPresentationControl(main, "NativeStoreGossip");
            } else {
                await Click(() => CaptureResidentPoint(main, cain.PositionX, cain.PositionY));
            }
            await Until(() => {
                if (questId == 0) {
                    if (hud.NativeTopicNarration is not { } topic
                        || mixer.Catalog?.TryGetDialogue(topic.Symbol, out var clip) != true
                        || !mixer.IsEffectPlaying(clip.Id)) return false;
                    narration = new DialogueEvent { MessageId = topic.MessageId, Text = topic.Text };
                } else if (main.ObservedRecentEventSequenceEnd > evidenceCursor) {
                    narration = main.ObservedRecentEvents.Select(message => message.Dialogue)
                        .LastOrDefault(dialogue => dialogue is { MessageId: > 0 } && dialogue.QuestId == questId);
                }
                return narration is { Text.Length: > 0 } && IsPresentationControlVisible(main, "NativeDialogue")
                    && main.FindChild("NativeDialogueText", true, false) is Label text
                    && text.IsVisibleInTree() && text.Text == narration.Text && hud.NativeDialogueTextPaints
                    && !IsPresentationControlVisible(main, "NativeTownStore")
                    && audio["Speech"].Counter.AdvancingSamples > speechStart;
            }, "Cain's native topic text and speech did not play.", 15);
            await Save("quest-text");
            await ClickPresentationControl(main, "CloseNativeDialogue");
            if (IsPresentationControlVisible(main, "NativeStoreTopics"))
                await ClickPresentationControl(main, "NativeStoreBack");
            if (IsPresentationControlVisible(main, "NativeTownStore"))
                await ClickPresentationControl(main, "NativeStoreLeave");

            current = "stairs";
            var travel = TravelNativeClassRouteAsync(main, directory, destination: 1);
            await Until(() => screens.LoadingArtVisible || travel.IsFaulted || travel.IsCanceled,
                "The Town stairs did not reveal the native loading art.", 125);
            if (travel.IsFaulted || travel.IsCanceled) await travel;
            await Save("stairs-loading");
            await travel;
            await Until(() => !screens.BlocksGameplay && IsNativeSceneViewportActive(main, 1),
                "The stairs did not reveal the admitted Cathedral scene.", 15);
            if (sections.IsVisibleInTree()) await ClickPresentationControl(main, "NativeMenuButton");
            await Save("cathedral");
            var mapDraws = hud.NativeAutomapDrawCount;
            await ClickPresentationControl(main, "NativeAutomapButton");
            await Until(() => IsPresentationControlVisible(main, "NativeAutomap") && hud.NativeAutomapDrawCount > mapDraws,
                "The native Cathedral automap did not draw admitted tiles.", 5);
            await Save("automap");
            await ClickPresentationControl(main, "NativeAutomapButton");

            current = "death";
            await Until(() => !IsPresentationControlVisible(main, "NativeAutomap"), "The Cathedral automap did not close.", 5);
            death = new(identity!.TickRateHz);
            await ReachPresentationDeathPromptAsync(main, screens, death);
            await Save("death");

            current = "restart-in-town";
            var restartSequence = main.ObservedLastQueuedSequence + 1;
            await ClickPresentationButton(screens, "Press ESC to restart in town.");
            await Until(() => {
                var state = ObserveNativeCommandBoundary(main);
                if (!AcceptanceCommandBoundary.CommandApplied(state, main.ObservedLastQueuedIntentSequence,
                    restartSequence, main.ObservedCommandWasApplied, "Restart in Town")) return false;
                Require(main.ObservedLastQueuedIntent == Command.IntentOneofCase.RestartTownRequested,
                    $"The native death prompt queued {main.ObservedLastQueuedIntent}.");
                return state.Player is { LevelId: 0, Life: > 0 } revived && revived.EntityId == hero.EntityId
                    && AuthoritativePlayerSettlement.IsSettled(revived, state.PendingCount)
                    && main.TransportConnected && !screens.BlocksGameplay && !screens.DeathRestartVisible
                    && IsNativeSceneViewportActive(main, 0);
            }, "The restart receipt did not settle the same living hero in the rendered Town.", 25);

            current = "game-menu";
            bool GameMenuReady() => menus.Visible && !menus.AtMain && !menus.Confirming
                && !main.ObservedMenuOperationPending;
            await PressAcceptanceKey(Key.Escape);
            await Until(GameMenuReady, "The game menu did not open and settle its host operation.", 20);
            await Save("game-menu");

            current = "options";
            var options = main.GetNode<OptionsPresentation>("GameOptions");
            await ClickPresentationButton(menus, "Options");
            await Until(() => options.Visible && !menus.Visible, "The game Options did not open.", 10);
            await Save("options");

            current = "key-bindings";
            await ClickPresentationButton(options, "Keyboard and Gamepad");
            var bindings = main.GetChildren().OfType<ClientBindingsPresentation>().Single();
            await Until(() => bindings.Visible, "The key bindings panel did not open.", 5);
            await Save("key-bindings");
            await ClickPresentationButton(bindings, "Back");
            await Until(() => !bindings.Visible && options.Visible, "Key bindings did not return to Options.", 5);
            await ClickPresentationControl(options, "PreviousMenu");
            await Until(() => !options.Visible && GameMenuReady(), "Options did not return to the game menu.", 5);

            current = "help";
            await ClickPresentationButton(menus, "Help");
            await Until(() => overlays.Visible && PresentationNodes<Label>(overlays).Any(label =>
                label.IsVisibleInTree() && label.Text == "Diablo Help"), "The native Help screen did not open.", 5);
            await Save("help");
            await ClickPresentationButton(overlays, "Back");
            await Until(() => !overlays.Visible && GameMenuReady(), "Help did not return to the game menu.", 5);

            current = "exit";
            await ClickPresentationButton(menus, "Exit to Main Menu");
            var confirm = PresentationNodes<ConfirmationDialog>(menus).Single();
            var confirmExit = confirm.GetOkButton();
            await Until(() => confirm.Visible && confirmExit.IsVisibleInTree() && !confirmExit.Disabled,
                "Exit did not open an actionable confirmation.", 5);
            await Save("exit-confirmation");
            confirmExit.GrabFocus();
            await Until(() => confirmExit.HasFocus(), "The Exit confirmation did not receive focus.", 5);
            await PressControlKey(confirm, Key.Enter);
            await Until(() => menus.AtMain && !main.TransportConnected && main.ObservedSnapshot is null && main.ObservedRosterGameClosed,
                "Exit did not release the roster host and return to the menu.", 25);
            await Save("exit-to-main");
            exited = true;
            Require(audio.Values.All(value => value.Counter.AdvancingSamples > 0),
                $"Missing mixer playback: {string.Join(", ", audio.Where(pair => pair.Value.Counter.AdvancingSamples == 0).Select(pair => pair.Key))}.");
            Summary(null);
            GD.Print("Native presentation capture passed.");
        } catch (Exception error) {
            Summary(error.Message);
            throw;
        } finally {
            GetTree().ProcessFrame -= SampleAudio;
            // On a failed stage the owned roster host still needs normal exit cleanup.
            if (!exited && main is not null)
                await main.CleanupPresentationCaptureAsync();
        }
    }

    private async Task ReachPresentationDeathPromptAsync(Main main, NativeScreenPresentation screens, PresentationCaptureDeath death)
    {
        var clock = Stopwatch.StartNew();
        var nextPlan = TimeSpan.Zero;
        ulong? revision = null;
        var dead = false;
        var activity = "waiting for a Cathedral snapshot";
        while (clock.Elapsed < TimeSpan.FromSeconds(PresentationCaptureDeath.TimeoutSeconds)) {
            if (revision != main.ObservedSnapshotRevision) {
                revision = main.ObservedSnapshotRevision;
                dead = false;
                if (main.ObservedSnapshot is { } snapshot && snapshot.Players.SingleOrDefault() is { } player) {
                    var previousSamples = death.Samples.Count;
                    var waitForDamage = death.Observe(snapshot, player, clock.Elapsed);
                    if (death.Samples.Count > previousSamples) GD.Print($"Presentation death: {death.Samples[^1]}.");
                    dead = player.Life == 0;
                    if (dead) {
                        activity = "waiting for the native restart prompt after lethal damage";
                    } else if (waitForDamage) {
                        activity = "waiting in enemy contact or after a hit";
                    } else if (main.TransportConnected && !screens.BlocksGameplay && clock.Elapsed >= nextPlan
                        && AuthoritativePlayerSettlement.IsSettled(player, main.ObservedPendingCommandCount)
                        && snapshot.LevelGeometry.FirstOrDefault(level => level.LevelId == player.LevelId) is { } geometry) {
                        nextPlan = clock.Elapsed + TimeSpan.FromMilliseconds(250);
                        var walk = death.ChooseWalk(snapshot, player, geometry,
                            cell => main.IsWorldPointer(main.ObservedTileScreenPosition(cell.X, cell.Y)));
                        activity = "no reachable new enemy contact or down stairs";
                        if (walk is { } plan) {
                            activity = $"walking toward L{plan.Level} ({plan.Goal.X},{plan.Goal.Y}), attackers={plan.Attackers}";
                            var before = main.ObservedLastQueuedSequence;
                            // Ctrl-click always walks, even if the mouse would otherwise target a monster or a floor item.
                            await Click(() => main.ObservedTileScreenPosition(plan.Step.X, plan.Step.Y), walk: true);
                            Require(main.ObservedLastQueuedSequence == before || main.ObservedLastQueuedIntent == Command.IntentOneofCase.MoveRequested,
                                $"Death capture issued {main.ObservedLastQueuedIntent}; life (Q6): {death.LifeHistory()}.");
                        }
                    }
                }
            }
            if (dead && screens.DeathRestartVisible && main.TransportConnected && main.ObservedPendingCommandCount == 0)
                return;
            await Frame();
        }
        var receipt = main.ObservedCommandResult;
        throw new InvalidOperationException($"Native death capture exceeded {PresentationCaptureDeath.TimeoutSeconds}s while {activity}. "
            + $"Connected={main.TransportConnected}, pending={main.ObservedPendingCommandCount}, last receipt={receipt?.Status}/{receipt?.RejectReason}. "
            + $"Life (Q6): {death.LifeHistory()}.");
    }

    private async Task CapturePanelAsync(Main main, string button, string panel, string step, Func<string, Task> save)
    {
        await ClickPresentationControl(main, $"Native{button}Button");
        await Until(() => IsPresentationControlVisible(main, panel), $"The native {button} panel did not open.", 5);
        Require(!IsPresentationControlVisible(main, "HudSections"), $"The native {button} opened the temporary HUD.");
        await save(step);
        await ClickPresentationControl(main, $"Native{button}Button");
        await Until(() => !IsPresentationControlVisible(main, panel), $"The native {button} panel did not close.", 5);
    }

    private async Task ApproachPresentationResident(Main main, TownCaptureRoute route, NativeTownResidentSnapshot resident)
    {
        for (var attempt = 0; attempt < 24; attempt++) {
            await CaptureSettled(main, $"approaching resident {resident.TownerId}");
            var player = main.TownCapturePlayer;
            if (NativeDistance(player.X, player.Y, resident.PositionX, resident.PositionY) <= 1) return;
            var next = CaptureResidentWaypoint(main, route, player.X, player.Y, resident.PositionX, resident.PositionY);
            await Click(main.ObservedTileScreenPosition(next.X, next.Y), walk: true);
            await CaptureSettled(main, $"resident {resident.TownerId} waypoint");
            Require((main.TownCapturePlayer.X, main.TownCapturePlayer.Y) == next,
                $"The resident approach did not reach ({next.X},{next.Y}).");
        }
        throw new InvalidOperationException($"The Town approach to resident {resident.TownerId} exceeded 24 waypoints.");
    }

    private static bool IsPresentationControlVisible(Node root, string name)
        => root.FindChild(name, true, false) is Control control && control.IsVisibleInTree()
            && control.GetGlobalRect().HasArea()
            && control.GetViewport().GetVisibleRect().Encloses(control.GetGlobalRect());

    private Task ClickPresentationControl(Node root, string name)
        => ClickPresentationButton((Button)(root.FindChild(name, true, false)
            ?? throw new InvalidOperationException($"Missing presentation control {name}.")));

    private async Task ClickPresentationButton(Node root, string text)
    {
        Button? target = null;
        await Until(() => (target = PresentationNodes<Button>(root)
                .SingleOrDefault(button => button.IsVisibleInTree() && button.Text == text)) is not null,
            $"Presentation button '{text}' did not become visible.", 5);
        await ClickPresentationButton(target!);
    }

    private async Task ClickPresentationButton(Button button)
    {
        var scroll = button.GetParent();
        while (scroll is not null && scroll is not ScrollContainer) scroll = scroll.GetParent();
        var container = scroll as ScrollContainer;
        await WaitForHudControlLayoutAsync(button, () => container?.GetGlobalRect() ?? GetViewport().GetVisibleRect(), () => {
            if (container is null) return;
            if (button.FocusMode != Control.FocusModeEnum.None) button.GrabFocus();
            container.EnsureControlVisible(button);
        }, $"Presentation control {button.Text}", requireEnabled: true);
        await Click(() => button.GetGlobalRect().GetCenter());
    }

    private static IEnumerable<T> PresentationNodes<T>(Node root) where T : Node
    {
        foreach (var child in root.GetChildren()) {
            if (child is T match) yield return match;
            foreach (var nested in PresentationNodes<T>(child)) yield return nested;
        }
    }
}
