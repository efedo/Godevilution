using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * CheckPlrSpell and TryIconCurs for human Classic play: the right click casts the readied spell at what the cursor
 * selected, the hero says why it cannot, and Heal Other, Resurrect, Telekinesis and the class skills put up their
 * cursor and wait for a target. Debug and scripted runs keep HandleRightWorldClick.
 */
public partial class Main
{
    private NativeHeldSpell heldSpell;

    private static uint NativeSpell(AuthoritativeSpellSource source) => NativeSpellIds.ToNative(source);

    private bool ClassicSpellInput => ClassicInterface && HumanPlay && world is not null;

    /** RightMouseDown over the world, from TryIconCurs on. False leaves the click to HandleRightWorldClick. */
    private bool TryClassicRightClick(Vector2 pointer, Vector2I target)
    {
        heldSpell = NativeHeldSpell.None;
        if (!ClassicSpellInput || model.Snapshot?.Players.FirstOrDefault() is not { Life: > 0 } player) return false;
        if (SpellCursorUp()) return ClickSpellCursor(pointer, target, rightButton: true);
        // An item on the cursor ignores the click; the oil cursor goes back to the hand.
        if (player.HeldItem is not null || hud?.ClassicCursorActive == true) return true;
        if (hud?.NativeOwnedItemTargeting == true) {
            hud.ClearItemSelection();
            return true;
        }
        heldSpell = CastClassicSpell(player, pointer, target, null);
        return true;
    }

    /** True with a spell cursor up. A spell armed for a left click, which only Debug does, is disarmed instead. */
    private bool SpellCursorUp()
    {
        if (cursorSpell is null) spellSourceArmed = false;
        return spellSourceArmed;
    }

    /** CheckPlrSpell for the readied spell, or for a quick-cast spell; returns what a held button repeats. */
    private NativeHeldSpell CastClassicSpell(PlayerSnapshot player, Vector2 pointer, Vector2I target, AuthoritativeSpellSource? spell)
    {
        var sources = AuthoritativeSpellSourceSelector.GetSources(model.Snapshot);
        var source = spell ?? ResolveReadiedPointerSpell(sources) ?? SelectedSpellSource(sources) ?? zeroLevelReadied;
        if (RefuseClassicCast(player, source)) return NativeHeldSpell.None;
        if (NativeSpellCursor.Arms(NativeSpell(source!), source!.Kind)) {
            ArmSpellCursor(source);
            return NativeHeldSpell.None;
        }
        // Shift casts at the tile, not at the monster or player on it.
        return CastAtCursor(player, source, pointer, target, tileOnly: ShiftKeyDown);
    }

    /** RepeatPlayerAction for a spell: the right button is still down and the hero can act again. */
    private void UpdateHeldSpell(PlayerSnapshot player)
    {
        if (heldSpell == NativeHeldSpell.None) return;
        if (!ClassicSpellInput || !RightButtonDown) {
            heldSpell = NativeHeldSpell.None;
            return;
        }
        // Only the hand cursor repeats.
        if (spellSourceArmed || player.HeldItem is not null || hud?.ClassicCursorActive == true || hud?.NativeOwnedItemTargeting == true
            || waitingCast is not null || PendingCommands != 0 || !NativeSpellCursor.CanAct(player, model.CurrentTick)) return;
        var pointer = WorldPointer;
        if (!IsWorldPointer(pointer) || PanelTakesPointer) return;
        var pick = world!.TryNativeCursorPick(pointer, null, out var selected) ? selected : null;
        if (!NativeSpellCursor.Repeats(heldSpell, pick, !player.HostileMode)) return;
        var sources = AuthoritativeSpellSourceSelector.GetSources(model.Snapshot);
        var source = ResolveReadiedPointerSpell(sources) ?? SelectedSpellSource(sources) ?? zeroLevelReadied;
        // A refusal is spoken once and ends the repeat (LastPlayerAction = None).
        if (RefuseClassicCast(player, source) || NativeSpellCursor.Arms(NativeSpell(source!), source!.Kind)) {
            heldSpell = NativeHeldSpell.None;
            return;
        }
        // PlayerActionType::Spell repeats as with Shift held: at the tile, whatever walked onto it.
        CastAtCursor(player, source, pointer, world.ScreenToTile(pointer), tileOnly: heldSpell == NativeHeldSpell.Tile);
    }

    /** NewCursor for a waiting spell. The readied spell stays as it is. */
    private void ArmSpellCursor(AuthoritativeSpellSource source)
    {
        hud?.ClearItemSelection();
        cursorSpell = source;
        spellSourceArmed = true;
        if (NativeSpellCursor.NeedsInventory(NativeSpell(source))) hud?.OpenInventoryForTool();
    }

    /** The cast at cursPosition, at the monster or player the cursor selected where CheckPlrSpell sends one. */
    private NativeHeldSpell CastAtCursor(PlayerSnapshot player, AuthoritativeSpellSource source, Vector2 pointer, Vector2I target,
        bool tileOnly = false)
    {
        var picks = world!.TryNativeCursorPick(pointer, null, out var pick);
        if (pick is { } hit) target = new(hit.X, hit.Y);
        var friendly = !player.HostileMode;
        // Without native art there is no cursor selection; the tile's occupant stands in for it.
        var entity = picks ? NativeSpellCursor.CastTarget(pick, source.TargetingKind, friendly, tileOnly)
            : tileOnly ? 0 : ResolveVisibleCastTargetEntityId(target, player, source.TargetingKind);
        if (!picks && friendly && model.Snapshot!.Players.Any(other => other.EntityId == entity)) entity = 0;
        SendCast(player, CreateCastRequest(target, source, entity));
        return NativeSpellCursor.Held(NativeSpell(source), pick, friendly, tileOnly);
    }

    /**
     * PerformSpellAction (player_controls.cpp) for the spells that need a target beside the gamepad hero; true when that
     * settles the press. A monster in reach keeps CheckPlayerNearby from selecting a player. Resurrect never finds one:
     * a dead player's tile no longer holds him (FixPlrWalkTags), so the original always refuses it here.
     */
    private bool TryClassicPadCast(PlayerSnapshot player, AuthoritativeSpellSource? source, bool monsterSelected)
    {
        if (!ClassicSpellInput || source?.SpellId is not (NativeSpellCursor.HealOther or NativeSpellCursor.Resurrect)
            && source is not { SpellId: NativeSpellCursor.TrapDisarm, Kind: CastSourceKind.Ability }) return false;
        var at = AuthoritativePlayerPositionProjection.Resolve(player);
        var facing = (int)player.FacingDirection;
        NativePadCandidate? target = source.SpellId switch {
            NativeSpellCursor.HealOther when !monsterSelected => NativePadTargets.Player(at.X, at.Y, facing,
                model.Snapshot!.Players.Skip(1)
                    .Where(other => other.Life > 0 && other.LevelId == player.LevelId && world!.IsTileLit(other.PositionX, other.PositionY))
                    .Select(other => new NativePadCandidate(other.EntityId, other.PositionX, other.PositionY))),
            NativeSpellCursor.TrapDisarm when player.LevelId != 0 && !PadItemNearby(at.X, at.Y)
                => NativePadTargets.Object(at.X, at.Y, facing, (x, y) => world!.HoverObjectEntityIdAt(new(x, y))),
            _ => null,
        };
        if (target is not { } found) SayHero(new(NativeHeroSpeech.ICantCastThatHere));
        else if (RefuseClassicCast(player, source)) return true;
        else if (source.SpellId == NativeSpellCursor.HealOther)
            SendCast(player, CreateCastRequest(new(found.X, found.Y), source, found.Id));
        // CMD_DISARMXY: disarm, then operate; a barrel is struck instead.
        else if (world!.ObjectEntityIdAt(new(found.X, found.Y)) is null) Queue(new Command { AttackRequested = new() { TargetEntityId = found.Id } });
        else if (model.Snapshot!.Objects.FirstOrDefault(value => value.EntityId == found.Id)?.TrapArmed == true)
            Queue(new Command { DisarmTrapRequested = new() { ObjectEntityId = found.Id } });
        else Queue(new Command { OperateObjectRequested = new() { ObjectEntityId = found.Id } });
        return true;
    }

    /** FindItemOrObject prefers an item, and then selects no object. */
    private bool PadItemNearby(int x, int y)
    {
        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
                if (world!.WorldItemEntityIdAt(new(x + dx, y + dy)) is not null) return true;
        return false;
    }

    /** cursPosition with the pointer off the world: the last tile it pointed at, else the one the hero faces. */
    private void CastAtLastTile(PlayerSnapshot player, AuthoritativeSpellSource source)
    {
        var origin = AuthoritativePlayerPositionProjection.Resolve(player);
        var (dx, dy) = NativeCursorPaste.Offset((int)player.FacingDirection);
        var tile = hud?.LastCursorTile(player.LevelId) ?? new(origin.X + dx, origin.Y + dy);
        SendCast(player, CreateCastRequest(new(tile.X, tile.Y), source, 0));
    }

    /**
     * UseInvItem for a scroll used in the inventory or belt; true when that settles the use. Debug shares it, with its
     * own armed left click for a target; scripted runs never cast this way.
     */
    private bool UseScroll(PlayerItemReference reference, ItemStateSnapshot item)
    {
        if (!HumanPlay || !PlayConnected || SessionMenuBlocksGameInput
            || model.Snapshot?.Players.FirstOrDefault() is not { Life: > 0 } player) return false;
        var use = NativeSpellCursor.UseScroll(item, reference.Location, player.LevelId == 0, hud?.NativeSpellInfo(NativeSpellIds.ToNative(item)));
        if (use == NativeScrollUse.None) return false;
        if (use == NativeScrollUse.Nothing) return true;
        var source = AuthoritativeSpellSourceSelector.GetSources(model.Snapshot).FirstOrDefault(row => row.Kind == CastSourceKind.ConsumableItem
            && row.SourceItem is { } held && held.Location == reference.Location && held.Slot == reference.Slot);
        if (source is null) return false;
        if (use == NativeScrollUse.Aim) {
            if (ClassicSpellInput) ArmSpellCursor(source);
            else ReadySpellSource(source, armLeftClick: true);
            return true;
        }
        var pointer = WorldPointer;
        if (world is not null && IsWorldPointer(pointer)) CastAtCursor(player, source, pointer, world.ScreenToTile(pointer));
        else CastAtLastTile(player, source);
        return true;
    }

    /** CheckPlrSpell with the cursor over an open side panel: only a few spells work there. */
    private void CastOverPanel()
    {
        if (!ClassicSpellInput || spellSourceArmed || AuthorityBlocksGameplayInput
            || model.Snapshot?.Players.FirstOrDefault() is not { Life: > 0, ActiveStoreId: 0, HeldItem: null } player
            || hud?.ClassicCursorActive == true) return;
        var sources = AuthoritativeSpellSourceSelector.GetSources(model.Snapshot);
        var source = ResolveReadiedPointerSpell(sources) ?? SelectedSpellSource(sources) ?? zeroLevelReadied;
        if (source is not null && !NativeSpellCursor.CastsOverPanel(NativeSpell(source)) || RefuseClassicCast(player, source)) return;
        if (NativeSpellCursor.Arms(NativeSpell(source!), source!.Kind)) ArmSpellCursor(source);
        else CastAtLastTile(player, source);
    }

    /** The waiting spell's source as the player holds it now; a spent scroll is replaced by another of its spell. */
    private AuthoritativeSpellSource? WaitingSpell()
        => cursorSpell is { } waiting ? NativeSpellCursor.Current(waiting, AuthoritativeSpellSourceSelector.GetSources(model.Snapshot)) : null;

    /** TryIconCurs on a click over a panel; true when the click ends there. */
    private bool ClickSpellCursorOverPanel(bool rightButton)
    {
        if (!ClassicSpellInput || !spellSourceArmed || cursorSpell is null) return false;
        var source = WaitingSpell();
        var click = source is null ? NativeSpellCursorClick.Release : NativeSpellCursor.PanelClick(NativeSpell(source), rightButton);
        if (click == NativeSpellCursorClick.Continue) return false;
        spellSourceArmed = false;
        if (click == NativeSpellCursorClick.CastAtCursor && model.Snapshot?.Players.FirstOrDefault() is { Life: > 0 } player)
            CastAtLastTile(player, source!);
        return click != NativeSpellCursorClick.ReleaseAndContinue;
    }

    /** The hero says why the spell cannot be cast; nothing is sent then. */
    private bool RefuseClassicCast(PlayerSnapshot player, AuthoritativeSpellSource? source)
    {
        if (NativeSpellCursor.Refusal(source, player, source is null ? null : hud?.NativeSpellInfo(NativeSpell(source))) is not { } line)
            return false;
        SayHero(new(line));
        return true;
    }

    /** TryIconCurs on a left click; false when no spell cursor is up. */
    private bool TryClassicSpellCursorClick(Vector2 pointer, Vector2I target)
        => ClassicSpellInput && SpellCursorUp() && ClickSpellCursor(pointer, target, rightButton: false);

    private bool ClickSpellCursor(Vector2 pointer, Vector2I target, bool rightButton)
    {
        if (WaitingSpell() is not { } source) {
            spellSourceArmed = false;
            return true;
        }
        var pick = world!.TryNativeCursorPick(pointer, NativeSpellCursor.Pointer(NativeSpell(source)), out var selected) ? selected : null;
        var click = NativeSpellCursor.Click(NativeSpell(source), pick, rightButton);
        spellSourceArmed = false;
        switch (click) {
        case NativeSpellCursorClick.Cast when pick is { } hit && model.Snapshot?.Players.FirstOrDefault() is { Life: > 0 } caster:
            SendCast(caster, CreateCastRequest(new(hit.X, hit.Y), source, hit.Id));
            break;
        case NativeSpellCursorClick.CastAtCursor when model.Snapshot?.Players.FirstOrDefault() is { Life: > 0 } player:
            CastAtCursor(player, source, pointer, target);
            break;
        case NativeSpellCursorClick.Continue:
            // LeftMouseCmd runs with the cursor still up, so the hero can walk to the other player first.
            // It still selects no monster, so the click walks past one beside the friend.
            clickCursor = NativeSpellCursor.Pointer(NativeSpell(source));
            try {
                HandlePrimaryWorldClick(pointer, target, walkOnEmpty: true);
            } finally {
                clickCursor = null;
                spellSourceArmed = true;
            }
            break;
        case NativeSpellCursorClick.ReleaseAndContinue:
            HandlePrimaryWorldClick(pointer, target, walkOnEmpty: !rightButton);
            break;
        }
        return true;
    }
}
