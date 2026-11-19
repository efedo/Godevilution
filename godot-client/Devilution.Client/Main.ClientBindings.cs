using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private readonly GodotClientBindings clientBindings = new();
    // Native spell hotkeys identify both the spell and its source kind.
    private readonly (uint SpellId, CastSourceKind Source)[] quickSpells = new (uint, CastSourceKind)[12];
    private long quickSpellGeneration;

    private static bool MenuBack(InputEvent input) => input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }
        or InputEventJoypadButton { ButtonIndex: JoyButton.B or JoyButton.Back, Pressed: true };

    private bool HandleBoundInput(InputEvent input)
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return false;
        var key = input as InputEventKey;
        if (key is { Pressed: true, Echo: false } && IsGameSpeedKey(key.Keycode, out var speedDirection)) {
            if (hud?.TryZoomNativeAutomapKey(key, speedDirection) != true) AdjustGameSpeed(speedDirection);
            return true;
        }
        var action = clientBindings.Press(input);
        switch (action) {
        case ClientAction.Diagnostics: hud?.ToggleDiagnostics(); return true;
        case ClientAction.HighContrast: hud?.ToggleHighContrast(); return true;
        case ClientAction.Gamma: AdjustBrightness(key?.ShiftPressed == true ? -1 : 1); return true;
        }
        if (client?.IsConnected != true) return false;
        if (key is not null && TryDismissQuestText(key)) return true;
        if (key is { Keycode: Key.Escape, Pressed: true, Echo: false } || action == ClientAction.GameMenu)
            return HandleGameBack();
        if (action is not { } bound) return false;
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

        switch (bound) {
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
        case ClientAction.StandGround: break;
        default: return false;
        }
        return true;
    }

    private bool HandleGameBack()
    {
        if (routeTravel.Active || interactionTravel.Active) CancelTravel();
        else if (ConfirmTownRestart()) return true;
        else if (spellSourceArmed) {
            spellSourceArmed = false;
            hud?.SetStatus("Left click walks again; right click casts the readied spell.");
        } else if (hud?.DismissNativeHud() != true) {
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

    private void HandleBoundWorldAction(ClientAction action, bool controller)
    {
        if (world is null || model.Snapshot is not { Players.Count: > 0 } snapshot
            || snapshot.Players[0] is not { Life: > 0, ActiveStoreId: 0, StashOpen: false } player) return;
        var pointer = PointerPosition(GetViewport());
        if (!controller && !IsWorldPointer(pointer)) return;
        if (hud?.TryDismissNativeDialogue() == true) return;
        CancelTravel("Travel cancelled by manual input.");

        var target = world.ScreenToTile(pointer);
        if (controller) {
            if (action is ClientAction.Attack or ClientAction.Cast
                && NearbyCombatTile(snapshot, player, out var combat)) target = combat;
            else if (action == ClientAction.Cast) {
                var reserved = AuthoritativePlayerPositionProjection.Resolve(player);
                target = new(reserved.X, reserved.Y);
            } else if (!NearbyInteractionTile(player, secondary: action == ClientAction.Interact, out target)) {
                return;
            }
            pointer = world.ScreenPositionForTile(target.X, target.Y);
        }

        switch (action) {
        case ClientAction.Attack:
            if (!BeginCombatTargetAttack(world.CombatTargetEntityIdAt(target), viaBinding: true, pad: controller)
                && (model.QuestTownerInteractionAt(target.X, target.Y) is not null
                    || model.TownerGreetingAt(target.X, target.Y) is not null))
                HandlePrimaryWorldClick(pointer, target, walkOnEmpty: false);
            break;
        case ClientAction.Interact:
            HandlePrimaryWorldClick(pointer, target, walkOnEmpty: false);
            break;
        case ClientAction.Cast:
            if (CreateCastRequest(target) is { } cast) Queue(new Command { CastRequested = cast });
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

    private bool NearbyInteractionTile(PlayerSnapshot player, bool secondary, out Vector2I target)
    {
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++) {
            target = new(player.PositionX + dx, player.PositionY + dy);
            if (secondary ? world?.ObjectEntityIdAt(target) is not null || world?.WorldItemEntityIdAt(target) is not null
                    || world?.PortalEntityIdAt(target) is not null || model.WarpTriggerAt(target.X, target.Y)?.Available == true
                : model.TownerGreetingAt(target.X, target.Y) is not null || model.QuestTownerInteractionAt(target.X, target.Y) is not null)
                return true;
        }
        target = default;
        return false;
    }

    private void UseQuickSpell(int slot, bool controller)
    {
        if (quickSpellGeneration != modelGeneration) {
            Array.Clear(quickSpells);
            quickSpellGeneration = modelGeneration;
        }
        var sources = frameSpellSources.GetSources(model.Snapshot);
        if (hud?.NativeSpellSelectionOpen == true) {
            if (AuthoritativeSpellSourceSelector.Select(sources, selectedSpellSourceKey) is { } selected) {
                var identity = (selected.SpellId, selected.Kind);
                var existing = Array.IndexOf(quickSpells, identity);
                if (existing >= 0) quickSpells[existing] = default;
                quickSpells[slot] = identity;
                hud.SetStatus($"Quick spell {slot + 1}: {selected.DisplayName}");
            }
        } else if (sources.FirstOrDefault(source => (source.SpellId, source.Kind) == quickSpells[slot]) is { } source) {
            SelectSpellSource(source.Key);
            if (options.QuickCast) HandleBoundWorldAction(ClientAction.Cast, controller);
        }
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
