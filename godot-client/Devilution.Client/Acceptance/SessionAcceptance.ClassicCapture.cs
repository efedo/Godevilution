using System.Diagnostics;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;
using IOPath = System.IO.Path;

namespace Devilution.Client.Acceptance;

/**
 * The windowed Classic capture: drives the Classic front end and the in-game screens with injected keys and clicks,
 * saving each screen and a copy outlined with its reference geometry (ClassicCapturePlan). Optional screens that cannot
 * be reached are recorded as skipped; a missing required screen fails the run. The manifest is written on failure too.
 */
public partial class SessionAcceptance
{
    private async Task RunClassicCaptureAsync(string directory)
    {
        Main? main = null;
        AuthoritativeServerIdentity? identity = null;
        PlayerSnapshot? hero = null;
        var shots = new List<ClassicCaptureShot>();
        var current = "initialize";
        var inGame = false;
        string? failure = null;
        var failed = false;

        void Summary()
        {
            var passed = failure is null && ClassicCapturePlan.Passed(shots, main?.ObservedSupportsMultiplayer == true);
            WriteEvidence(directory, ClassicCapturePlan.EvidenceFile, new {
                Passed = passed, Failure = failure, CurrentStep = current, Interface = main?.ObservedClassicInterface == true ? "Classic" : "Debug",
                Mode = identity?.GameMode.ToString(), ContentHash = identity?.ContentManifestHash,
                RulesetHash = identity?.RulesetIdentityHash, EntityId = hero?.EntityId, Hero = hero?.CharacterName,
                Visible = DisplayServer.GetName() != "headless", Shots = shots,
                Screens = ClassicCapturePlan.Screens,
                Reference = "Outlines are the pure native layouts in 640x480 frame pixels; no retail art is copied.",
            }, overwrite: true);
        }

        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++) await Frame();
        }

        async Task Wait(Func<bool> condition, string message, double seconds = 10, Func<string>? detail = null)
        {
            var clock = Stopwatch.StartNew();
            while (!condition()) {
                Require(clock.Elapsed.TotalSeconds < seconds, clock.Elapsed.TotalSeconds < seconds ? "" : message + detail?.Invoke());
                await Frame();
            }
        }

        async Task Key(Key key)
        {
            await PressAcceptanceKey(key);
            await Frames(2);
        }

        async Task Type(string text)
        {
            foreach (var letter in text) {
                var key = char.ToUpperInvariant(letter) is >= 'A' and <= 'Z' and var upper ? Godot.Key.A + (upper - 'A')
                    : letter is >= '0' and <= '9' ? Godot.Key.Key0 + (letter - '0') : Godot.Key.None;
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = true });
                await Frame();
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = false });
                await Frame();
            }
        }

        // Classic renders into a 640x480 content-scaled viewport; input arrives in window pixels.
        async Task ClickAt(Vector2 point, MouseButton button = MouseButton.Left, bool walk = false)
        {
            var window = GetViewport().GetScreenTransform() * point;
            // Panels read the pointer itself rather than parsed motion events.
            ClientPointer.Scripted = point;
            Input.ParseInputEvent(new InputEventMouseMotion { Position = window, GlobalPosition = window });
            await Frame();
            Input.ParseInputEvent(new InputEventMouseButton {
                ButtonIndex = button, Position = window, GlobalPosition = window, Pressed = true, CtrlPressed = walk,
            });
            await Frame();
            Input.ParseInputEvent(new InputEventMouseButton {
                ButtonIndex = button, Position = window, GlobalPosition = window, Pressed = false, CtrlPressed = walk,
            });
            await Frames(2);
        }

        Func<bool> covered = () => false;
        async Task Save(string name, string? note = null)
        {
            await Frames(6);
            // Matched by node name: the type filter does not know script classes.
            await Wait(() => !main.FindChildren(nameof(NativeMenuCanvas), "", true, false).OfType<NativeMenuCanvas>()
                .Any(canvas => canvas.IsVisibleInTree() && canvas.Fading), $"The menu fade did not finish for {name}.");
            Require(!covered(), $"A movie or the title covered {name}.");
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            SaveImage(name, image, note);
        }

        // The image is the root's 640x480 frame, a Debug window, or the presented window of window-16x9.
        void SaveImage(string name, Image image, string? note)
        {
            var file = ClassicCapturePlan.FileName(name);
            Require(image.SavePng(IOPath.Combine(directory, file)) == Error.Ok, $"Could not save {file}.");
            var rects = ClassicCapturePlan.ReferenceRects(name);
            string? reference = null;
            if (rects.Count > 0) {
                image.Convert(Image.Format.Rgba8);
                var data = image.GetData();
                ClassicCapturePlan.DrawOutlines(data, image.GetWidth(), image.GetHeight(), rects.Select(rect => rect.Rect), (0, 255, 64));
                using var outlined = Image.CreateFromData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, data);
                reference = ClassicCapturePlan.ReferenceName(name);
                Require(outlined.SavePng(IOPath.Combine(directory, reference)) == Error.Ok, $"Could not save {reference}.");
            }
            shots.Add(new(name, "Captured", file, reference, rects.Count, image.GetWidth(), image.GetHeight(), note));
            GD.Print($"Classic capture: {name}");
        }

        void Skip(string name, string reason)
        {
            shots.Add(new(name, "Skipped", null, null, 0, 0, 0, reason));
            GD.Print($"Classic capture skipped {name}: {reason}");
        }

        // A failed screen is recorded and fails the run at the end, so one run reports every failure. A required screen
        // without a recovery is one the rest of the run depends on, so it stops the run at once.
        async Task Screen(string name, Func<Task> reach, Func<Task>? recover = null)
        {
            current = name;
            try {
                await reach();
            } catch (Exception error) when (error is InvalidOperationException && (recover is not null
                || !ClassicCapturePlan.IsRequired(ClassicCapturePlan.Screen(name), main.ObservedSupportsMultiplayer))) {
                shots.Add(new(name, "Failed", null, null, 0, 0, 0, error.Message));
                GD.PushWarning($"Classic capture could not reach {name}: {error.Message}");
                if (recover is not null) await recover();
            }
        }

        try {
            Require(DisplayServer.GetName() != "headless", "The Classic capture requires a normal window.");
            main = GD.Load<PackedScene>("res://Main.tscn").Instantiate<Main>();
            AddChild(main);
            var screens = main.GetNode<NativeScreenPresentation>("NativeScreens");
            var menus = main.GetNode<SessionMenuPresentation>("SessionMenus");
            var overlays = main.GetChildren().OfType<NativeMenuScreenPresentation>().Single();
            var hud = main.GetChildren().OfType<HudPresentation>().Single();
            covered = () => screens.IsPlayingMovie || !inGame && overlays.Visible;
            Require(main.ObservedClassicInterface, "The Classic capture did not get the Classic interface (is the native UI pack set up?).");
            NativeMenuNavigation? Navigation() => (menus.FindChild("NativeMenuCanvas", true, false) as NativeMenuCanvas)?.Navigation;
            bool MenuHas(string text) => menus.NativeVisible && Navigation()?.List?.Items.Any(item => item.Text == text) == true;
            bool AtMainMenu() => menus.NativeVisible && menus.AtMain && MenuHas("Single Player");
            // The class list of a new hero (single or multiplayer); the host may offer fewer than three classes.
            bool AtClassList() => menus.NativeVisible && Navigation() is { List: not null, TextInput: null }
                && main.ObservedClassicMenuStep.Contains("/Class/", StringComparison.Ordinal);

            async Task Choose(string text)
            {
                await Wait(() => MenuHas(text), $"The Classic menu has no '{text}'.");
                // The main menu ignores choices while a menu operation (such as leaving a game) is still running.
                await Wait(() => !main.ObservedMenuOperationPending, $"A menu operation kept '{text}' busy.", 30);
                for (var i = 0; i < 16; i++) {
                    var navigation = Navigation()!;
                    if (navigation.List!.Items[navigation.SelectedItem].Text == text) break;
                    await Key(Godot.Key.Down);
                }
                var selected = Navigation()!;
                Require(selected.List!.Items[selected.SelectedItem].Text == text, $"Could not focus '{text}'.");
                await Key(Godot.Key.Enter);
            }

            async Task BackToMainMenu()
            {
                // Esc on the main menu would select Exit Diablo, so stop as soon as it shows.
                for (var i = 0; i < 12 && !AtMainMenu(); i++) {
                    await Key(Godot.Key.Escape);
                    await Frames(10);
                }
                await Wait(AtMainMenu, "The Classic front end did not return to the main menu.");
            }

            current = "intro";
            // The main menu is built under the startup movies and the title splash, which own the input while they
            // show. Skip them, then wait until the intro has finished (Intro Once turns Off) and the menu stays alone.
            var intro = Stopwatch.StartNew();
            for (var quiet = 0; quiet < 60;) {
                Require(intro.Elapsed.TotalSeconds < 90, "The startup movies and title did not yield to the Classic main menu.");
                if (screens.BlocksGameplay) {
                    quiet = 0;
                    if (screens.ObservedMovie is not null) await Key(Godot.Key.Escape);
                    else await Frame();
                    continue;
                }
                if (overlays.Visible) {
                    quiet = 0;
                    await Key(Godot.Key.Enter);
                    await Frames(10);
                    continue;
                }
                quiet = AtMainMenu() && main.ObservedIntroOption != ClientIntro.Once ? quiet + 1 : 0;
                await Frame();
            }

            await Screen("main-menu", () => Save("main-menu"));
            await Screen("settings", async () => {
                await Choose("Settings");
                await Wait(() => main.ObservedClassicSettingsOpen && menus.NativeVisible, "The Classic settings menu did not open.");
                await Save("settings");
                await BackToMainMenu();
            }, BackToMainMenu);

            // With no heroes, Single Player goes straight to the class list.
            await Screen("hero-class", async () => {
                await Choose("Single Player");
                await Wait(AtClassList, "The Classic class list did not open.");
                await Save("hero-class");
            });
            await Screen("hero-name", async () => {
                await Key(Godot.Key.Enter);
                await Wait(() => Navigation()?.TextInput is not null, "The Classic name entry did not open.");
                await Type(ClassicCapturePlan.HeroName);
                var typed = Navigation()?.TextInput?.Value;
                Require(typed == ClassicCapturePlan.HeroName, $"The name field held '{typed}' after typing.");
                await Save("hero-name");
                await Key(Godot.Key.Enter);
                await Wait(() => MenuHas("Normal"), "Creating the hero did not reach the difficulty step.", 15);
            });
            await Screen("hero-list", async () => {
                await Key(Godot.Key.Escape);
                await Wait(() => MenuHas(ClassicCapturePlan.HeroName), "Esc from the difficulty did not return to the hero list.",
                    5, () => $" Step {main.ObservedClassicMenuStep}; items: "
                        + string.Join(", ", Navigation()?.List?.Items.Select(item => item.Text) ?? []));
                await Save("hero-list");
                await Choose(ClassicCapturePlan.HeroName);
            });
            await Screen("difficulty", async () => {
                await Wait(() => MenuHas("Normal"), "The hero did not reach the difficulty step.");
                await Save("difficulty");
                await Choose("Normal");
            });
            current = "campaign";
            await Frames(10);
            if (main.ObservedSupportsNativeCampaign && main.ObservedClassicMenuStep.Contains("Campaign", StringComparison.Ordinal)) {
                await Screen("campaign", async () => {
                    await Save("campaign");
                    await Key(Godot.Key.Enter);
                });
            } else {
                Skip("campaign", "The host offers no quest campaign step.");
            }

            current = "enter-town";
            await Wait(() => main.TransportConnected && main.ObservedSnapshot?.Players is { Count: 1 } players
                    && players[0] is { LevelId: 0, CharacterName: ClassicCapturePlan.HeroName }
                    && !screens.BlocksGameplay && IsNativeSceneViewportActive(main, 0)
                    && IsPresentationControlVisible(main, "NativeControlPanel"),
                "The Classic hero did not enter Town.", 90);
            inGame = true;
            identity = main.ObservedIdentity;
            hero = main.ObservedSnapshot!.Players[0].Clone();
            Require(identity?.GameMode == GameMode.SinglePlayer, "The capture did not start a single-player game.");

            bool PanelOpen(string name) => IsPresentationControlVisible(main, name);
            bool WorldClear() => !main.ObservedClassicGameMenuActive && !hud.NativeTownStoreVisible && !hud.ClassicStashVisible
                && !hud.SpeedbookOpen && !hud.ClassicHelpOpen && hud.ClassicGoldInput is null
                && !new[] { "NativeInventorySheet", "NativeCharacterSheet", "NativeQuestLog", "NativeSpellbook", "NativeAutomap" }.Any(PanelOpen);
            async Task ClearWorld()
            {
                for (var i = 0; i < 8 && !WorldClear(); i++) {
                    if (PanelOpen("NativeAutomap")) await Key(Godot.Key.Tab);
                    else await Key(Godot.Key.Escape);
                    await Frames(10);
                }
                await Wait(WorldClear, "The Classic screens did not close.", 10);
            }
            async Task Toggle(string name, Key key, Func<bool> open)
            {
                await ClearWorld();
                await Key(key);
                await Wait(open, $"{key} did not open the {name}.", 5);
                await Save(name);
                await Key(key);
                await Wait(() => !open(), $"{key} did not close the {name}.", 5);
            }

            await Screen("control-panel", () => Save("control-panel"));
            await Screen("inventory", async () => {
                await ClearWorld();
                await Key(Godot.Key.I);
                await Wait(() => PanelOpen("NativeInventorySheet"), "I did not open the inventory.", 5);
                await Save("inventory");
            });

            Vector2 InventoryPoint(int slot) => NativeInvSlots.Rects[slot].At(NativeInvSlots.Rects[slot].X + NativeHudGeometry.SideWidth,
                NativeInvSlots.Rects[slot].Y) is var rect ? new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f) : default;
            await Screen("inventory-held-item", async () => {
                var player = main.ObservedSnapshot!.Players[0];
                var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
                var index = Enumerable.Range(0, player.Inventory.Count)
                    .FirstOrDefault(i => layout.Anchors[i] >= 0 && !NativeInfoBox.IsGold(player.Inventory[i].State), -1);
                int? slot = index >= 0 ? NativeInvSlots.InvFirst + layout.Anchors[index]
                    : NativeItemRules.At(player, NativeInvSlots.HandLeft) is not null ? NativeInvSlots.HandLeft : null;
                Require(slot is not null, "The hero carries no item to hold.");
                var point = InventoryPoint(slot!.Value);
                await ClickAt(point);
                try {
                    await Wait(() => hud.ClassicCursorActive, "Clicking the item did not put it on the cursor.", 5);
                } catch (Exception failure) {
                    throw new InvalidOperationException($"{failure.Message} Aimed at {point}, pointer at {ClientPointer.In(GetViewport())}; {hud.ClassicLiftState}.", failure);
                }
                await Save("inventory-held-item");
                await ClickAt(point);
                await Wait(() => !hud.ClassicCursorActive && main.ObservedPendingCommandCount == 0,
                    "The held item did not return to its slot.", 10);
            }, async () => {
                if (hud.ClassicCursorActive) await Key(Godot.Key.Escape);
            });
            await Screen("gold-split", async () => {
                var player = main.ObservedSnapshot!.Players[0];
                var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
                var index = Enumerable.Range(0, player.Inventory.Count)
                    .FirstOrDefault(i => layout.Anchors[i] >= 0 && NativeInfoBox.IsGold(player.Inventory[i].State), -1);
                if (index < 0) {
                    shots.Add(new("gold-split", "Skipped", null, null, 0, 0, 0, "The hero has no gold pile in the pack."));
                    return;
                }
                if (!PanelOpen("NativeInventorySheet")) await Key(Godot.Key.I);
                // UseInvItem: right-clicking gold starts the drop prompt.
                await ClickAt(InventoryPoint(NativeInvSlots.InvFirst + layout.Anchors[index]), MouseButton.Right);
                await Wait(() => hud.ClassicGoldInput is not null && PanelOpen("NativeGoldSplit"), "Right-clicking gold did not open the prompt.", 5);
                await Type("5");
                await Save("gold-split");
                await Key(Godot.Key.Escape);
            }, ClearWorld);

            await Screen("character", () => Toggle("character", Godot.Key.C, () => PanelOpen("NativeCharacterSheet")), ClearWorld);
            await Screen("quest-log", () => Toggle("quest-log", Godot.Key.Q, () => PanelOpen("NativeQuestLog")), ClearWorld);
            await Screen("speedbook", () => Toggle("speedbook", Godot.Key.S, () => hud.SpeedbookOpen), ClearWorld);
            await Screen("help", () => Toggle("help", Godot.Key.F1, () => hud.ClassicHelpOpen), ClearWorld);
            await Screen("automap", () => Toggle("automap", Godot.Key.Tab, () => PanelOpen("NativeAutomap")), ClearWorld);

            async Task OpenResident(uint towner)
            {
                await ClearWorld();
                var resident = main.ObservedSnapshot!.NativeTownResidents.Single(entry => entry.TownerId == towner);
                await ApproachClassicResident(main, resident, ClickAt);
                await ClickAt(CaptureResidentPoint(main, resident.PositionX, resident.PositionY));
                await Wait(() => hud.NativeTownStoreVisible && hud.ClassicStore.IsOpen, $"Resident {towner} did not open the store text.", 10);
            }
            async Task ChooseStoreLine(string text)
            {
                var store = hud.ClassicStore;
                var line = Enumerable.Range(0, store.Lines.Count).FirstOrDefault(i => store.Lines[i].Text == text
                    && store.Lines[i].Type == NativeStoreLineType.Selectable, -1);
                Require(line >= 0, $"The store shows no '{text}'.");
                for (var i = 0; i < 30 && store.CurrentLine != line; i++) await Key(Godot.Key.Down);
                Require(store.CurrentLine == line, $"Could not focus '{text}'.");
                await Key(Godot.Key.Enter);
            }
            await Screen("store-menu", async () => {
                await OpenResident(0);
                await Save("store-menu");
            }, ClearWorld);
            await Screen("store-buy", async () => {
                Require(hud.ClassicStore.Active == NativeTalk.Smith, "Griswold's menu is not open.");
                await ChooseStoreLine("Buy basic items");
                await Wait(() => hud.ClassicStore.Active == NativeTalk.SmithBuy && hud.ClassicStore.Lines.Any(line => line.Value > 0),
                    "Griswold's buy list did not receive its stock.", 10);
                await Save("store-buy");
                await ClearWorld();
            }, ClearWorld);
            await Screen("stash", async () => {
                await OpenResident(7);
                await ChooseStoreLine("Access Storage");
                await Wait(() => hud.ClassicStashVisible, "Access Storage did not open the stash.", 10);
                await Save("stash");
                await ClearWorld();
            }, ClearWorld);

            await Screen("witch-menu", async () => {
                await OpenResident(6);
                await Save("witch-menu");
            }, ClearWorld);
            await Screen("witch-buy", async () => {
                Require(hud.ClassicStore.Active == NativeTalk.Witch, "Adria's menu is not open.");
                await ChooseStoreLine("Buy items");
                await Wait(() => hud.ClassicStore.Active == NativeTalk.WitchBuy && hud.ClassicStore.Lines.Any(line => line.Value > 0),
                    "Adria's buy list did not receive its stock.", 10);
                await Save("witch-buy");
                await Key(Godot.Key.Escape);
                await Wait(() => hud.ClassicStore.Active == NativeTalk.Witch, "Esc did not return to Adria's menu.", 5);
            }, ClearWorld);
            await Screen("witch-recharge", async () => {
                if (hud.ClassicStore.Active != NativeTalk.Witch) await OpenResident(6);
                await ChooseStoreLine("Recharge staves");
                await Wait(() => hud.ClassicStore.Active == NativeTalk.WitchRecharge, "Recharge staves did not open its list.", 10);
                await Save("witch-recharge");
                await ClearWorld();
            }, ClearWorld);
            // Wirt withholds his item until the host has taken the 50 gold look fee.
            await Screen("boy-premium", async () => {
                var gold = main.ObservedSnapshot!.Players[0].Gold;
                Require(gold >= ClassicCapturePlan.WirtLookFee, $"The hero has {gold} gold, less than Wirt's {ClassicCapturePlan.WirtLookFee} gold look fee.");
                await OpenResident(8);
                const string look = "What have you got?";
                await Wait(() => hud.ClassicStore.Lines.Any(line => line.Text == look), "Wirt offers nothing to look at.", 5);
                await ChooseStoreLine(look);
                await Wait(() => hud.ClassicStore.Active == NativeTalk.BoyBuy && hud.ClassicStore.Lines.Any(line => line.Value > 0),
                    "Wirt did not show his item after the look fee.", 10);
                await Wait(() => main.ObservedSnapshot!.Players[0].Gold != gold, "The look fee was not taken.", 5);
                var taken = (long)gold - main.ObservedSnapshot!.Players[0].Gold;
                Require(taken == ClassicCapturePlan.WirtLookFee, $"The look fee took {taken} gold, not {ClassicCapturePlan.WirtLookFee}.");
                await Save("boy-premium", $"Look fee {taken} gold.");
                await ClearWorld();
            }, ClearWorld);
            await Screen("smith-premium", async () => {
                await OpenResident(0);
                await ChooseStoreLine("Buy premium items");
                await Wait(() => hud.ClassicStore.Active == NativeTalk.SmithPremiumBuy && hud.ClassicStore.Lines.Any(line => line.Value > 0),
                    "Griswold's premium list did not open with its stock.", 10);
                await Save("smith-premium");
                await ClearWorld();
            }, ClearWorld);

            // A walk step, then the Run key held as a real key event: the next step must take half the ticks.
            await Screen("run-walk", async () => {
                Require(main.ObservedRunAllowed, "The host does not allow running.");
                var runKey = main.ObservedKey(ClientAction.Run);
                Require(runKey != Godot.Key.None, "Run has no keyboard key.");
                await ClearWorld();
                var walk = await MeasureClassicStep(main, ClickAt);
                // Each measured step starts from Stand, where the host adds one tick (native frame -1).
                Require(!walk.Running && walk.Ticks == ClassicCapturePlan.WalkStepTicks + 1,
                    $"A walk step took {walk.Ticks} ticks (running {walk.Running}); expected {ClassicCapturePlan.WalkStepTicks + 1}.");
                GetViewport().GuiReleaseFocus();
                Input.ParseInputEvent(new InputEventKey { Keycode = runKey, PhysicalKeycode = runKey, Pressed = true });
                try {
                    await Frames(2);
                    var run = await MeasureClassicStep(main, ClickAt);
                    Require(run.Running && run.Ticks == ClassicCapturePlan.RunStepTicks + 1,
                        $"A held-Run step took {run.Ticks} ticks (running {run.Running}); expected {ClassicCapturePlan.RunStepTicks + 1}.");
                    await Save("run-walk", $"First walk step {walk.Ticks} ticks; held {runKey} step {run.Ticks} ticks.");
                } finally {
                    Input.ParseInputEvent(new InputEventKey { Keycode = runKey, PhysicalKeycode = runKey, Pressed = false });
                    await Frames(2);
                }
            }, ClearWorld);

            // The presenter's own output at a 16:9 size, where the root texture would show neither letterbox nor filter.
            await Screen("window-16x9", async () => {
                await ClearWorld();
                var window = GetWindow();
                var (size, mode) = (window.Size, window.Mode);
                var wide = new Vector2I(ClassicCapturePlan.WideWidth, ClassicCapturePlan.WideHeight);
                try {
                    if (mode != Window.ModeEnum.Windowed) window.Mode = Window.ModeEnum.Windowed;
                    window.Size = wide;
                    await Wait(() => window.Size == wide, $"The window did not take {wide.X}x{wide.Y}.", 5);
                    await Frames(10);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = main.ObservedPresentedWindow();
                    Require(image is not null, "Classic is not drawn by the frame presenter.");
                    Require(image!.GetWidth() == wide.X && image.GetHeight() == wide.Y,
                        $"The presented window is {image.GetWidth()}x{image.GetHeight()}, not {wide.X}x{wide.Y}.");
                    SaveImage("window-16x9", image, $"Presented window, filter {main.ObservedScalingFilter}.");
                } finally {
                    window.Size = size;
                    if (window.Mode != mode) window.Mode = mode;
                    await Frames(10);
                }
            }, ClearWorld);

            await Screen("game-menu", async () => {
                await ClearWorld();
                await Key(Godot.Key.Escape);
                await Wait(() => main.ObservedClassicGameMenuActive && main.ObservedClassicGameMenuItemCount == 5,
                    "Esc did not open the single-player game menu.", 10);
                await Save("game-menu");
            });
            async Task GameMenuChoose(string text)
            {
                for (var i = 0; i < 8 && main.ObservedClassicGameMenuCurrentText != text; i++) await Key(Godot.Key.Down);
                Require(main.ObservedClassicGameMenuCurrentText == text, $"The game menu could not focus '{text}'.");
                await Key(Godot.Key.Enter);
            }
            await Screen("game-options", async () => {
                await GameMenuChoose("Options");
                await Wait(() => main.ObservedClassicGameMenuItemCount == 6, "Options did not open.", 5);
                await Save("game-options");
                await Key(Godot.Key.Escape);
            });

            // The bound switch key (` by default) switches the running game between Classic and Debug and back. The capture is the one
            // acceptance run that may switch; its launcher-isolated user data takes the saved choice and is deleted.
            bool ClassicFrame() => GetTree().Root is { ContentScaleMode: Window.ContentScaleModeEnum.Viewport } root
                && root.ContentScaleSize == new Vector2I(ClientFrame.ClassicWidth, ClientFrame.ClassicHeight);
            bool ClassicCanvasShown() => main.FindChildren(nameof(NativeMenuCanvas), "", true, false)
                .OfType<CanvasItem>().Any(canvas => canvas.IsVisibleInTree());
            int Tooltips() => hud.FindChildren("*", nameof(Control), true, false).OfType<Control>()
                .Count(control => control.TooltipText.Length > 0);
            var classicTooltips = 0;
            async Task SwitchInterface(bool toClassic)
            {
                await Wait(() => !main.ObservedMenuOperationPending, "A menu operation kept the interface switch busy.");
                var toggle = main.ObservedInterfaceToggleKey;
                Require(toggle != Godot.Key.None, "The interface switch has no keyboard key.");
                await Key(toggle);
                await Wait(() => main.ObservedClassicInterface == toClassic,
                    $"{toggle} did not switch the interface to {(toClassic ? "Classic" : "Debug")}.", 5);
                await Frames(10);
            }
            async Task BackToClassic()
            {
                if (!main.ObservedClassicInterface) await SwitchInterface(toClassic: true);
                await ClearWorld();
            }
            await Screen("switch-to-debug", async () => {
                Require(!main.ObservedInterfaceForced, "The Classic capture must be free to switch the interface.");
                var userData = IOPath.GetFullPath(OS.GetUserDataDir());
                Require(userData.StartsWith(IOPath.GetFullPath(IOPath.GetTempPath()), StringComparison.OrdinalIgnoreCase)
                    && userData.Contains("Godevilution-Godot-", StringComparison.Ordinal),
                    $"The switch would save into user data outside the isolated capture root: {userData}.");
                await ClearWorld();
                Require(main.ObservedClassicInterface && ClassicFrame() && hud.ClassicInterface, "Classic was not showing before the switch.");
                classicTooltips = Tooltips();
                await SwitchInterface(toClassic: false);
                Require(!ClassicFrame(), "Debug still uses the 640x480 Classic frame.");
                Require(!ClassicCanvasShown(), "A Classic menu canvas is still visible under Debug.");
                Require(!hud.ClassicInterface, "The HUD kept the Classic panel under Debug.");
                Require(Tooltips() > classicTooltips, $"The Debug HUD tooltips did not come back ({Tooltips()} vs {classicTooltips} in Classic).");
                await Save("switch-to-debug");
            }, BackToClassic);
            async Task DebugZoom(string name, int percent)
            {
                Require(!main.ObservedClassicInterface, "The Debug interface is not showing.");
                var (reset, zoomIn, zoomOut) = (main.ObservedKey(ClientAction.ZoomReset), main.ObservedKey(ClientAction.ZoomIn),
                    main.ObservedKey(ClientAction.ZoomOut));
                Require(reset != Godot.Key.None && zoomIn != Godot.Key.None && zoomOut != Godot.Key.None, "The Debug zoom keys are unbound.");
                await Key(reset);
                await Wait(() => main.ObservedDebugZoom == DebugWorldZoom.Default, $"{reset} did not reset the zoom.", 5);
                for (var i = 0; i < DebugWorldZoom.Steps.Count && main.ObservedDebugZoom != percent; i++)
                    await Key(percent < DebugWorldZoom.Default ? zoomOut : zoomIn);
                Require(main.ObservedDebugZoom == percent, $"The zoom keys reached {main.ObservedDebugZoom}%, not {percent}%.");
                await Frames(10);
                await Save(name, $"Debug zoom {percent}%.");
            }
            // A failed zoom step stays in Debug, which switch-to-classic needs.
            await Screen("debug-zoom-75", () => DebugZoom("debug-zoom-75", 75), () => Task.CompletedTask);
            await Screen("debug-zoom-200", () => DebugZoom("debug-zoom-200", 200), () => Task.CompletedTask);
            if (!main.ObservedClassicInterface && main.ObservedKey(ClientAction.ZoomReset) is var zoomReset && zoomReset != Godot.Key.None)
                await Key(zoomReset);
            await Screen("switch-to-classic", async () => {
                Require(!main.ObservedClassicInterface, "The Debug interface is not showing.");
                await SwitchInterface(toClassic: true);
                Require(ClassicFrame() && hud.ClassicInterface, "Classic did not restore its 640x480 frame and native panel.");
                Require(Tooltips() <= classicTooltips, $"Classic kept Debug tooltips ({Tooltips()} vs {classicTooltips} before).");
                await Save("switch-to-classic");
            }, BackToClassic);
            await Screen("game-menu-switch", async () => {
                await ClearWorld();
                await Key(Godot.Key.Escape);
                await Wait(() => main.ObservedClassicGameMenuActive, "Esc did not open the Classic game menu.", 10);
                await SwitchInterface(toClassic: false);
                Require(main.ObservedInGameMenu && !main.ObservedClassicGameMenuActive && !ClassicCanvasShown(),
                    "The game menu was not redrawn by the Debug interface.");
                await Save("game-menu-switch");
                await SwitchInterface(toClassic: true);
                await Wait(() => main.ObservedClassicGameMenuActive, "The switch key did not bring back the Classic game menu.", 5);
                await ClearWorld();
            }, BackToClassic);
            Require(main.ObservedClassicInterface, "The capture did not end the switch in Classic.");

            Skip("death-menu", ClassicCapturePlan.DeathSkipReason);

            current = "leave-game";
            await ClearWorld();
            await Key(Godot.Key.Escape);
            await Wait(() => main.ObservedClassicGameMenuActive, "Esc did not reopen the game menu.", 10);
            await GameMenuChoose("New Game");
            await Wait(() => AtMainMenu() && !main.TransportConnected && main.ObservedSnapshot is null,
                "New Game did not return to the Classic main menu.", 30);
            inGame = false;

            await Screen("mp-connection", async () => {
                await Choose("Multi Player");
                await Wait(() => main.ObservedClassicMenuStep.EndsWith("/Connection", StringComparison.Ordinal),
                    "Multi Player did not open the connection list.", 10, () => $" Step {main.ObservedClassicMenuStep}.");
                await Save("mp-connection");
            }, BackToMainMenu);
            await Screen("mp-selgame", async () => {
                Require(main.ObservedClassicMenuStep.EndsWith("/Connection", StringComparison.Ordinal), "The connection list is not open.");
                await Key(Godot.Key.Enter);
                await Wait(AtClassList, "The multiplayer class list did not open.", 10);
                await Key(Godot.Key.Enter);
                await Wait(() => Navigation()?.TextInput is not null, "The multiplayer name entry did not open.");
                await Type(ClassicCapturePlan.MultiplayerHeroName);
                await Key(Godot.Key.Enter);
                await Wait(() => main.ObservedClassicMenuStep.EndsWith("/Actions", StringComparison.Ordinal),
                    "The multiplayer hero did not reach the game selection.", 15);
                await Save("mp-selgame");
            }, BackToMainMenu);

            // Talk and the chat log need a multiplayer game: Create Game from the game selection, with default choices.
            var multiplayerGame = false;
            async Task LeaveToMainMenu()
            {
                if (inGame) {
                    await ClearWorld();
                    await Key(Godot.Key.Escape);
                    await Wait(() => main.ObservedClassicGameMenuActive, "Esc did not open the multiplayer game menu.", 10);
                    await GameMenuChoose("New Game");
                    await Wait(() => AtMainMenu() && !main.TransportConnected && main.ObservedSnapshot is null,
                        "New Game did not leave the multiplayer game.", 30);
                    inGame = false;
                }
                await BackToMainMenu();
            }
            await Screen("talk-panel", async () => {
                if (!main.ObservedSupportsMultiplayer) {
                    Skip("talk-panel", ClassicCapturePlan.MultiplayerSkipReason);
                    return;
                }
                Require(main.ObservedClassicMenuStep.EndsWith("/Actions", StringComparison.Ordinal), "The multiplayer game selection is not open.");
                await Choose("Create Game");
                var create = Stopwatch.StartNew();
                while (!(main.TransportConnected && main.ObservedSnapshot?.Players is { Count: > 0 }
                    && !screens.BlocksGameplay && IsNativeSceneViewportActive(main, 0) && IsPresentationControlVisible(main, "NativeControlPanel"))) {
                    Require(create.Elapsed.TotalSeconds < 90, $"Create Game did not enter Town (step {main.ObservedClassicMenuStep}).");
                    // Difficulty, the campaign, the game name and the password; Enter would cancel the connection progress.
                    if (menus.NativeVisible && !main.ObservedMenuOperationPending
                        && !main.ObservedClassicMenuStep.EndsWith("/Connecting", StringComparison.Ordinal) && Navigation() is { } step) {
                        if (step.TextInput is { Value.Length: 0 }) await Type("capture");
                        await Key(Godot.Key.Enter);
                        await Frames(10);
                    }
                    await Frame();
                }
                inGame = multiplayerGame = true;
                await Wait(() => hud.ChatAvailable, "Chat is not available in the multiplayer game.", 10);
                var talkKey = main.ObservedKey(ClientAction.Chat);
                Require(talkKey != Godot.Key.None, "Talk has no keyboard key.");
                await Key(talkKey);
                await Wait(() => hud.TalkOpen, $"{talkKey} did not open the talk panel.", 5);
                await Type("hello");
                await Save("talk-panel");
                await Key(Godot.Key.Enter);
                await Wait(() => !hud.TalkOpen, "Enter did not send the message.", 5);
            }, LeaveToMainMenu);
            await Screen("chat-log", async () => {
                if (!multiplayerGame || !inGame) {
                    Skip("chat-log", multiplayerGame ? "The multiplayer game was left after a talk-panel failure."
                        : main.ObservedSupportsMultiplayer ? "No multiplayer game was reached." : ClassicCapturePlan.MultiplayerSkipReason);
                    return;
                }
                var logKey = main.ObservedKey(ClientAction.ChatLog);
                Require(logKey != Godot.Key.None, "The chat log has no keyboard key.");
                await Key(logKey);
                await Wait(() => hud.ChatLogOpen, $"{logKey} did not open the chat log.", 5);
                await Save("chat-log");
                await Key(logKey);
                await Wait(() => !hud.ChatLogOpen, $"{logKey} did not close the chat log.", 5);
            }, LeaveToMainMenu);
            current = "leave-multiplayer";
            await LeaveToMainMenu();
            current = "done";
            Summary();
            Require(ClassicCapturePlan.Passed(shots, main.ObservedSupportsMultiplayer), "A Classic screen failed or a required one was not captured: "
                + string.Join(" ", shots.Where(shot => shot.Status == "Failed").Select(shot => $"{shot.Name}: {shot.Reason}")));
            GD.Print("Classic capture passed.");
        } catch (Exception error) {
            failure ??= error.Message;
            failed = true;
            Summary();
            throw;
        } finally {
            // A failed stage may leave a game running; the owned roster host always needs its normal exit.
            // A cleanup error only fails a run that otherwise passed in game; it never replaces the original failure.
            if (main is not null) {
                try { await main.CleanupPresentationCaptureAsync(); }
                catch (Exception cleanup) when (failed || !inGame) { GD.Print($"Classic capture cleanup: {cleanup.Message}"); }
            }
        }
    }

    /** Clicks a visible tile two to four steps away and returns the first step's ticks and run flag. */
    private async Task<(ulong Ticks, bool Running)> MeasureClassicStep(Main main, Func<Vector2, MouseButton, bool, Task> click)
    {
        await CaptureSettled(main, "before a measured step");
        var snapshot = main.ObservedSnapshot!;
        var route = new TownCaptureRoute(snapshot);
        var player = main.TownCapturePlayer;
        (int X, int Y)? target = null;
        // The route keeps clear of the cows, so they can be unreachable.
        foreach (var resident in snapshot.NativeTownResidents
            .Where(entry => route.ResidentDistance(player.X, player.Y, entry.PositionX, entry.PositionY) is > 1 and < int.MaxValue)
            .OrderByDescending(entry => NativeDistance(player.X, player.Y, entry.PositionX, entry.PositionY))) {
            for (var steps = 4; steps > 1 && target is null; steps--) {
                var candidate = route.TowardResident(player.X, player.Y, resident.PositionX, resident.PositionY, steps);
                if (candidate != (player.X, player.Y) && ClassicTileVisible(main, candidate)) target = candidate;
            }
            if (target is not null) break;
        }
        Require(target is not null, "No visible Town tile to walk to.");
        await click(main.ObservedTileScreenPosition(target!.Value.X, target.Value.Y), MouseButton.Left, true);
        var clock = Stopwatch.StartNew();
        while (true) {
            if (main.ObservedSnapshot?.Players.FirstOrDefault()?.CurrentAction is { Kind: PlayerActionKind.Move } move
                && move.EndTick > move.StartedAtTick) {
                var step = (move.EndTick - move.StartedAtTick, move.Running);
                await CaptureSettled(main, "after a measured step");
                return step;
            }
            Require(clock.Elapsed.TotalSeconds < 5, "The click did not start a walk step.");
            await Frame();
        }
    }

    // Above the control panel, inside the 640x480 frame and not over an open panel.
    private static bool ClassicTileVisible(Main main, (int X, int Y) tile)
    {
        var point = main.ObservedTileScreenPosition(tile.X, tile.Y);
        return point.X is > 16 and < 624 && point.Y is > 16 and < NativeHudGeometry.SideHeight - 16 && main.IsWorldPointer(point);
    }

    private async Task ApproachClassicResident(Main main, NativeTownResidentSnapshot resident, Func<Vector2, MouseButton, bool, Task> click)
    {
        var route = new TownCaptureRoute(main.ObservedSnapshot!);
        bool Visible((int X, int Y) tile) => ClassicTileVisible(main, tile);
        // Adria to Wirt crosses all of Town, so the walk is bounded by standing still rather than by a short waypoint count.
        (int X, int Y) last = (int.MinValue, int.MinValue);
        var stalled = 0;
        for (var attempt = 0; attempt < 120; attempt++) {
            await CaptureSettled(main, $"approaching resident {resident.TownerId}");
            var player = main.TownCapturePlayer;
            stalled = (player.X, player.Y) == last ? stalled + 1 : 0;
            last = (player.X, player.Y);
            Require(stalled < 6, $"The Classic approach to resident {resident.TownerId} stalled at {last}.");
            if (NativeDistance(player.X, player.Y, resident.PositionX, resident.PositionY) <= 1) return;
            (int X, int Y)? next = null;
            for (var steps = 5; steps > 0 && next is null; steps--) {
                var candidate = route.TowardResident(player.X, player.Y, resident.PositionX, resident.PositionY, steps);
                if (Visible(candidate)) next = candidate;
            }
            Require(next is not null, $"No visible Town approach reaches resident {resident.TownerId}.");
            await click(main.ObservedTileScreenPosition(next!.Value.X, next.Value.Y), MouseButton.Left, true);
            await CaptureSettled(main, $"resident {resident.TownerId} waypoint");
        }
        throw new InvalidOperationException($"The Classic approach to resident {resident.TownerId} exceeded 120 waypoints at {last}.");
    }
}
