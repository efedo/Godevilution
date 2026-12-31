using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private readonly GodotClientBindings clientBindings = new();
    private NativeSpellHotkeys quickSpells = new();
    private readonly Dictionary<string, NativeSpellHotkeys> changedSpellHotkeys = new(StringComparer.Ordinal);
    private string? quickSpellSettingsKey;
    private long quickSpellGeneration;

    private static bool MenuBack(InputEvent input) => input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }
        or InputEventJoypadButton { ButtonIndex: JoyButton.B or JoyButton.Back, Pressed: true };

    private bool HandleBoundInput(InputEvent input)
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return false;
        var key = input as InputEventKey;
        // PressKey checks DropGoldFlag before the keymapper: the gold prompt owns its keys first.
        if (client?.IsConnected == true && hud?.HandleClassicGoldInput(input) == true) return true;
        if (key is { Pressed: true, Echo: false } && IsGameSpeedKey(key.Keycode, out var speedDirection)) {
            // Native +/- only zoom the automap; game speed keys belong to the Debug interface.
            if (hud?.TryZoomNativeAutomapKey(key, speedDirection) != true && !ClassicInterface) AdjustGameSpeed(speedDirection);
            return true;
        }
        var action = clientBindings.Press(input);
        if (action is ClientAction.Gamma or ClientAction.BrightnessDown && !NativeGameMenus.BrightnessKeysAllowed(ClassicInterface,
                client?.IsConnected == true && model.Snapshot is not null, LocalPlayerIsDead))
            return false;
        switch (action) {
        case ClientAction.Diagnostics: hud?.ToggleDiagnostics(); return true;
        case ClientAction.HighContrast: hud?.ToggleHighContrast(); return true;
        // Native G only brightens and F darkens; Debug keeps Shift+G.
        case ClientAction.Gamma: AdjustBrightness(key?.ShiftPressed == true && !ClassicInterface ? -1 : 1); return true;
        case ClientAction.BrightnessDown: AdjustBrightness(-1); return true;
        }
        if (client?.IsConnected != true) return false;
        if (TryDismissQuestText(input, action)) return true;
        // The Classic store, gold prompt, quest log and help take their keys before the bindings, as PressKey does.
        if (hud?.HandleClassicTextInput(input) == true) return true;
        if (key is { Keycode: Key.Escape, Pressed: true, Echo: false } || action == ClientAction.GameMenu)
            return HandleGameBack();
        if (action is not { } bound) return false;
        // The pause keys must still resume a paused session.
        if (bound is ClientAction.Pause or ClientAction.PauseAlternate && HandleNativeKeyHook(bound)) return true;
        if (AuthorityBlocksGameplayInput) return true;
        if (HandleNativeKeyHook(bound)) return true;
        if (hud?.HandleBoundHudAction(bound, key?.ShiftPressed == true) == true) return true;
        if (ClientBindings.BeltSlot(bound) is >= 0 and var beltSlot) {
            if (key is { AltPressed: true } or { ShiftPressed: true }) return false;
            hud?.UseBoundBeltSlot((uint)beltSlot);
            return true;
        }
        if (ClientBindings.SpellSlot(bound) is >= 0 and var spellSlot) {
            UseQuickSpell(spellSlot, controller: key is null);
            return true;
        }

        // GetLeftStickOrDPadGameUIHandler: while the speedbook is open the pad directions belong to HotSpellMove
        // (UpdateSpeedbookPad), so their presses never step.
        if (key is null && hud?.SpeedbookOpen == true
            && bound is ClientAction.WalkUp or ClientAction.WalkDown or ClientAction.WalkLeft or ClientAction.WalkRight)
            return true;

        switch (bound) {
        // Native arrows only scroll the automap, which the HUD handled above.
        case ClientAction.StepUp or ClientAction.StepDown or ClientAction.StepLeft or ClientAction.StepRight when ClassicInterface: break;
        case ClientAction.WalkUp or ClientAction.WalkDown or ClientAction.WalkLeft or ClientAction.WalkRight:
            BeginBoundStep(HeldScreenWalkDirection(bound), held: true);
            break;
        case ClientAction.StepUp: BeginBoundStep(Vector2I.Up); break;
        case ClientAction.StepDown: BeginBoundStep(Vector2I.Down); break;
        case ClientAction.StepLeft: BeginBoundStep(Vector2I.Left); break;
        case ClientAction.StepRight: BeginBoundStep(Vector2I.Right); break;
        case ClientAction.Attack: HandleBoundWorldAction(bound, key is null); break;
        case ClientAction.Interact: HandleBoundWorldAction(bound, key is null); break;
        case ClientAction.Cast: HandleBoundWorldAction(bound, key is null); break;
        case ClientAction.Help: ShowGameHelp(); break;
        case ClientAction.Zoom: SetClientOptions(options with { Zoom = !options.Zoom }); break;
        case ClientAction.ZoomIn when !ClassicInterface: StepDebugZoom(1); break;
        case ClientAction.ZoomOut when !ClassicInterface: StepDebugZoom(-1); break;
        case ClientAction.ZoomReset when !ClassicInterface: SetClientOptions(options with { DebugZoom = DebugWorldZoom.Default }); break;
        case ClientAction.Smith: Queue(new Command { OpenStoreRequested = new OpenStoreRequested { StoreId = 1 } }); break;
        case ClientAction.BuyFirst: Queue(new Command { PurchaseRequested = new PurchaseRequested { StoreId = 1, StoreSlot = 0 } }); break;
        case ClientAction.Witch: Queue(AuthoritativeWitchStore.OpenCommand()); break;
        case ClientAction.ManaService: QueueIfConnected(new Command { RefillManaRequested = new RefillManaRequested() }); break;
        case ClientAction.DropHeld: DropHeldItemAtPlayer(); break;
        case ClientAction.FriendlyMode: RequestFriendlyModeToggle(); break;
        case ClientAction.PreviousSpell: CycleSpellSource(-1); break;
        case ClientAction.NextSpell: CycleSpellSource(1); break;
        case ClientAction.HealthPotion: UseBoundPotion(health: true); break;
        case ClientAction.ManaPotion: UseBoundPotion(health: false); break;
        case ClientAction.QuickSave: QuickSaveClassicGame(); break;
        case ClientAction.QuickLoad: QuickLoadClassicGame(); break;
        case ClientAction.StandGround: break;
        case ClientAction.Run: break;
        case ClientAction.Chat: hud?.StartTalk(); break;
        case ClientAction.ChatLog: hud?.ToggleChatLog(); break;
        case ClientAction.GameInfo: ShowGameInfo(); break;
        case ClientAction.PartyPanel: hud?.TogglePartyPanel(); break;
        case >= ClientAction.QuickMessage1 and <= ClientAction.QuickMessage4: SendQuickMessage(bound - ClientAction.QuickMessage1); break;
        default: return false;
        }
        return true;
    }

    private bool HandleGameBack()
    {
        // PressEscKey clears SpellSelectFlag and closes the panels in the same press.
        if (hud?.CloseNativeSpeedbook() == true) {
            hud.DismissNativeHud();
            return true;
        }
        if (routeTravel.Active || interactionTravel.Active) CancelTravel();
        else if (ConfirmTownRestart()) return true;
        else if (TryDisarmPointerSpell()) return true;
        else if (hud?.DismissNativeHud() != true) {
            if (sessionMenus is null) return false;
            OpenGameMenu();
        }
        return true;
    }

    private void BeginBoundStep(Vector2I direction, bool held = false)
    {
        if (direction == Vector2I.Zero || clientBindings.Held(ClientAction.StandGround)) return;
        if (held && client?.SupportsTargetCellPathing == true && model.Snapshot?.Players.FirstOrDefault() is { } walker) {
            var reserved = AuthoritativePlayerPositionProjection.Resolve(walker);
            var target = new Vector2I(reserved.X + direction.X, reserved.Y + direction.Y);
            lastHeldWalkTarget = target;
            heldWalkCadence.Submitted(reserved);
            QueueMoveTo(target);
        } else {
            Queue(new Command { MoveRequested = new MoveRequested { DirectionX = direction.X, DirectionY = direction.Y } }, direction);
        }
    }

    private void HandleBoundWorldAction(ClientAction action, bool controller, AuthoritativeSpellSource? spell = null)
    {
        if (world is null || model.Snapshot is not { Players.Count: > 0 } snapshot
            || snapshot.Players[0] is not { Life: > 0, ActiveStoreId: 0, StashOpen: false } player) return;
        var pointer = PointerPosition(GetViewport());
        if (!controller && !IsWorldPointer(pointer)) return;
        if (hud?.TryDismissNativeDialogue() == true) return;
        CancelTravel("Travel cancelled by manual input.");

        var target = world.ScreenToTile(pointer);
        var monsterSelected = false;
        if (controller) {
            if (action is ClientAction.Attack or ClientAction.Cast
                && NearbyCombatTile(snapshot, player, out var combat)) (target, monsterSelected) = (combat, true);
            else if (action == ClientAction.Cast) {
                var reserved = AuthoritativePlayerPositionProjection.Resolve(player);
                target = new(reserved.X, reserved.Y);
            } else if (action == ClientAction.Interact) {
                if (!TrySelectControllerSecondary(snapshot, player, out target)) return;
            } else if (!NearbyInteractionTile(player, secondary: false, out target)) {
                return;
            }
            pointer = world.ScreenPositionForTile(target.X, target.Y);
        }

        switch (action) {
        case ClientAction.Attack:
            if (!BeginBoundAttack(target.X, target.Y, controller)
                && (model.QuestTownerInteractionAt(target.X, target.Y) is not null
                    || model.TownerGreetingAt(target.X, target.Y) is not null))
                HandlePrimaryWorldClick(pointer, target, walkOnEmpty: false);
            break;
        case ClientAction.Interact:
            HandlePrimaryWorldClick(pointer, target, walkOnEmpty: false);
            break;
        case ClientAction.Cast when !controller && ClassicSpellInput:
            CastClassicSpell(player, pointer, target, spell);
            break;
        case ClientAction.Cast:
            var sources = AuthoritativeSpellSourceSelector.GetSources(snapshot);
            if (ClassicSpellInput) {
                var readied = spell ?? ResolveReadiedPointerSpell(sources) ?? SelectedSpellSource(sources) ?? zeroLevelReadied;
                if (TryClassicPadCast(player, readied, monsterSelected) || RefuseClassicCast(player, readied)) break;
            }
            var cast = spell is null ? CreateCastRequest(target) : CreateCastRequest(target, spell,
                ResolveVisibleCastTargetEntityId(target, player, spell.TargetingKind));
            if (cast is not null && ClassicSpellInput) SendCast(player, cast);
            else if (cast is not null) Queue(new Command { CastRequested = cast });
            break;
        }
    }

    private bool NearbyCombatTile(Snapshot snapshot, PlayerSnapshot player, out Vector2I target)
    {
        target = default;
        var distance = int.MaxValue;
        foreach (var monster in snapshot.Monsters) {
            var range = Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY));
            if (!monster.Alive || monster.IsPlayerMinion || range >= distance
                || world?.CombatTargetEntityIdAt(new(monster.PositionX, monster.PositionY)) != monster.EntityId)
                continue;
            distance = range;
            target = new(monster.PositionX, monster.PositionY);
        }
        return distance < int.MaxValue;
    }

    private NativeSpellHotkeys CurrentQuickSpells(out string? key)
    {
        key = persistentOptions && client is { } active
            ? NativeSpellHotkeys.SettingsKey(activeMenuHero?.Id, activeConnectionOptions?.Host,
                activeConnectionOptions?.Port ?? 0, active.SessionToken)
            : null;
        if (quickSpellGeneration != modelGeneration || quickSpellSettingsKey != key) {
            quickSpellGeneration = modelGeneration;
            quickSpellSettingsKey = key;
            quickSpells = ReadSpellHotkeys(key);
        }
        return quickSpells;
    }

    private void UseQuickSpell(int slot, bool controller)
    {
        CurrentQuickSpells(out var key);
        var sources = frameSpellSources.GetSources(model.Snapshot);
        if (hud?.NativeSpeedbookOpen == true) {
            // The QuickSpell action while SpellSelectFlag is set: SetSpeedSpell on the hovered icon only.
            if (hud.NativeSpeedbookSelection is { } hovered) {
                quickSpells.SetSpeedSpell(slot, hovered.SpellId, hovered.Kind);
                hud.InvalidateNativeSpeedbookHotkeys();
                if (key is not null) {
                    changedSpellHotkeys[key] = quickSpells;
                    optionsSaveDelay = 0.25;
                }
            }
        } else if (hud?.NativeSpellSelectionOpen == true) {
            if (SelectedSpellSource(sources) is { } selected) {
                if (quickSpells.Assign(slot, selected) && key is not null) {
                    changedSpellHotkeys[key] = quickSpells;
                    optionsSaveDelay = 0.25;
                }
                hud.SetStatus($"Quick spell {slot + 1}: {selected.DisplayName}");
            }
        } else {
            quickSpells.Activate(slot, sources, options.QuickCast, ReadySpellSource,
                source => HandleBoundWorldAction(ClientAction.Cast, controller, source));
        }
    }

    private NativeSpellHotkeys ReadSpellHotkeys(string? key)
    {
        if (key is null) return new();
        if (changedSpellHotkeys.TryGetValue(key, out var changed)) return changed;
        using var config = new ConfigFile();
        return config.Load(SettingsPath) == Error.Ok
            ? NativeSpellHotkeys.Load(new ConfigFileSettingsStore(config), key) : new();
    }

    private void UseBoundPotion(bool health)
    {
        if (hud is null || model.Snapshot?.Players.FirstOrDefault() is not { } player) return;
        for (uint slot = 0; slot < 8; slot++) {
            var item = player.Belt.FirstOrDefault(entry => entry.Slot == slot)?.State;
            if (item is null || item.Deleted) continue;
            var matches = item.ItemActionKind switch {
                ItemActionKind.RestorePartialLife or ItemActionKind.RestoreFullLife => health,
                ItemActionKind.RestorePartialMana or ItemActionKind.RestoreFullMana => !health,
                ItemActionKind.RestorePartialLifeAndMana or ItemActionKind.RestoreFullLifeAndMana => true,
                _ => false,
            };
            if (matches && hud.UseBoundBeltSlot(slot)) break;
        }
    }
}
