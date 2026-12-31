using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** What a click does with a target cursor (TryIconCurs, then LeftMouseDown or RightMouseDown). */
internal enum NativeSpellCursorClick
{
    /** Cast at the selected entity; the cursor goes back to the hand. */
    Cast,
    /** The cursor goes back to the hand and the click ends there. */
    Release,
    /** The cursor stays and the click continues as an ordinary one. */
    Continue,
    /** The cursor goes back to the hand and the click continues as an ordinary one. */
    ReleaseAndContinue,
    /** Cast at whatever the cursor points at, an entity or a bare tile; the cursor goes back to the hand. */
    CastAtCursor,
}

/** What UseInvItem does with a scroll. */
internal enum NativeScrollUse
{
    /** Not a scroll this path casts; Identify has its own cursor. */
    None,
    /** UseInvItem and UseStashItem end without a word: a dungeon spell in town, or a scroll in the stash. */
    Nothing,
    /** A cursor waits for the target click. */
    Aim,
    /** The spell is cast at the cursor's tile at once. */
    Cast,
}

/** LastPlayerAction for a spell: what a held right button repeats (RepeatPlayerAction). */
internal enum NativeHeldSpell { None, Tile, Monster, Player }

/** CheckPlrSpell (players.cpp) for the Classic right click, and the cursors its spells put up. Spell IDs are native. */
internal static class NativeSpellCursor
{
    internal const uint Identify = 5, ItemRepair = 26, StaffRecharge = 27, TrapDisarm = 28, Resurrect = 32, Telekinesis = 33, HealOther = 34;

    /** The missiles and skills that end in NewCursor and wait for a second click. */
    internal static bool Arms(uint spellId, CastSourceKind kind) => spellId switch {
        Resurrect or Telekinesis or HealOther => true,
        Identify or ItemRepair or StaffRecharge or TrapDisarm => kind == CastSourceKind.Ability,
        _ => false,
    };

    /** SpellDataFlags::Targeted (spelldat.tsv): a scroll of these waits with CURSOR_TELEPORT for its target. */
    internal static bool Targeted(uint spellId)
        => spellId is 1 or 3 or 6 or 7 or 8 or 12 or 13 or 15 or 20 or 21 or 23 or 30 or 31;

    /** The cursor a waiting spell shows. */
    internal static NativePointerMode Pointer(uint spellId)
        => Targeted(spellId) ? NativePointerMode.Teleport : NativeCursorSelection.ForSpell(spellId);

    /**
     * UseInvItem and UseItem for a scroll whose requirements are met. A scroll needs no mana or spell level, and town
     * refuses it silently, unlike CheckPlrSpell. The host consumes it when the spell takes effect (ConsumeScroll).
     */
    internal static NativeScrollUse UseScroll(ItemStateSnapshot item, PlayerItemLocation location, bool town, NativeUiSpellInfo? spell)
    {
        var id = NativeSpellIds.ToNative(item);
        if (item.SpellSourceKind != ItemSpellSourceKind.ConsumableItem || !NativeSpeedbook.IsValidSpell(id)) return NativeScrollUse.None;
        if (location == PlayerItemLocation.Stash) return NativeScrollUse.Nothing;
        if (location is not (PlayerItemLocation.Inventory or PlayerItemLocation.Belt) || item.ItemActionKind == ItemActionKind.Identify)
            return NativeScrollUse.None;
        if (town && !TownAllowed(id, spell)) return NativeScrollUse.Nothing;
        return Targeted(id) || Arms(id, CastSourceKind.ConsumableItem) ? NativeScrollUse.Aim : NativeScrollUse.Cast;
    }

    private static bool TownAllowed(uint spellId, NativeUiSpellInfo? spell)
        => spell?.TownAllowed ?? spellId is 2 or 5 or 26 or 27 or 32 or 34;

    /**
     * The entity of a cast with this under the cursor: CMD_SPELLID for a monster, CMD_SPELLPID for a living player unless
     * the hero is friendly, otherwise CMD_SPELLXY at the tile (0). Shift always casts at the tile.
     */
    internal static uint CastTarget(NativePickCandidate? pick, SpellTargetingKind kind, bool friendly, bool tileOnly)
        => tileOnly ? 0 : pick switch {
            { Kind: NativeHoverKind.Monster } monster when kind == SpellTargetingKind.CombatEntity => monster.Id,
            { Kind: NativeHoverKind.Player, Dead: false } player when !friendly
                && kind is SpellTargetingKind.CombatEntity or SpellTargetingKind.Player or SpellTargetingKind.Unspecified => player.Id,
            _ => 0,
        };

    /** CheckPlrSpell's LastPlayerAction after a cast; wall spells always repeat at the tile. */
    internal static NativeHeldSpell Held(uint spellId, NativePickCandidate? pick, bool friendly, bool tileOnly)
        => tileOnly || spellId is 6 or 24 ? NativeHeldSpell.Tile : pick switch {
            { Kind: NativeHoverKind.Monster } => NativeHeldSpell.Monster,
            { Kind: NativeHoverKind.Player, Dead: false } when !friendly => NativeHeldSpell.Player,
            _ => NativeHeldSpell.Tile,
        };

    /** RepeatPlayerAction: a spell first cast at a monster or player repeats only while the cursor selects one. */
    internal static bool Repeats(NativeHeldSpell held, NativePickCandidate? pick, bool friendly) => held switch {
        NativeHeldSpell.Tile => true,
        NativeHeldSpell.Monster => pick is { Kind: NativeHoverKind.Monster },
        NativeHeldSpell.Player => pick is { Kind: NativeHoverKind.Player } && !friendly,
        _ => false,
    };

    /** Commands that set a new destAction; potions, item moves and menus leave a waiting cast alone. */
    internal static bool ReplacesAction(Command.IntentOneofCase intent) => intent is Command.IntentOneofCase.MoveRequested
        or Command.IntentOneofCase.AttackRequested or Command.IntentOneofCase.CastRequested
        or Command.IntentOneofCase.OperateObjectRequested or Command.IntentOneofCase.DisarmTrapRequested
        or Command.IntentOneofCase.PickupWorldItemRequested or Command.IntentOneofCase.UsePortalRequested
        or Command.IntentOneofCase.TalkToTownerRequested or Command.IntentOneofCase.TalkToQuestRequested;

    /** CanChangeAction: standing, or past the action frame of an attack or a spell. */
    internal static bool CanAct(PlayerSnapshot player, ulong tick)
        => player.CombatMode == PlayerCombatMode.Stand
            || player.CurrentAction is { EffectApplied: true, Kind: PlayerActionKind.Attack or PlayerActionKind.Cast } action
                && tick >= action.ReadyTick;

    /**
     * The source to cast from now: the same one, or another of the same spell and kind when its item moved or was spent.
     * ConsumeScroll searches the inventory and belt only, so a stash scroll never stands in.
     */
    internal static AuthoritativeSpellSource? Current(AuthoritativeSpellSource waiting, IReadOnlyList<AuthoritativeSpellSource> sources)
    {
        AuthoritativeSpellSource? other = null;
        foreach (var source in sources) {
            if (source.SpellId != waiting.SpellId || source.Kind != waiting.Kind) continue;
            if (source.Key == waiting.Key) return source;
            if (source.SourceItem?.Location != PlayerItemLocation.Stash) other ??= source;
        }
        return other;
    }

    /** The readied spells CheckPlrSpell still casts with the cursor over an open side panel. */
    internal static bool CastsOverPanel(uint spellId) => spellId is 2 or Identify or 9 or ItemRepair or StaffRecharge;

    /** The skills whose cursor works on carried items and opens the inventory. */
    internal static bool NeedsInventory(uint spellId) => spellId is Identify or ItemRepair or StaffRecharge;

    /** CURSOR_HEALOTHER and CURSOR_RESURRECT never select a monster. */
    internal static bool PlayerOnly(NativePointerMode? cursor) => cursor is NativePointerMode.HealOther or NativePointerMode.Resurrect;

    /**
     * CheckPlrSpell's refusals as the line the hero says, or null when the cast goes on. source is null without a
     * readied spell; a level 0 spell is refused with "I can't cast that yet". Only memorized spells test mana.
     */
    internal static NativeHeroSpeech? Refusal(AuthoritativeSpellSource? source, PlayerSnapshot player, NativeUiSpellInfo? spell)
    {
        var id = source is null ? 0 : NativeSpellIds.ToNative(source);
        if (source is null || !NativeSpeedbook.IsValidSpell(id)) return NativeHeroSpeech.IDontHaveASpellReady;
        if (player.LevelId == 0 && !TownAllowed(id, spell))
            return NativeHeroSpeech.ICantCastThatHere;
        if (source.Kind != CastSourceKind.MemorizedSpell) return null;
        if (NativeSpellbookDetails.EffectiveLevel(source, player) <= 0) return NativeHeroSpeech.ICantCastThatYet;
        var mana = player.HasNativeMana ? player.NativeMana : player.Mana;
        return NativeCharacterPanelText.NoMana(player)
            || spell is { } info && mana < NativeSpellbookDetails.ManaCost(source, player, info) ? NativeHeroSpeech.NotEnoughMana : null;
    }

    /** TryIconCurs for the armed spell and the entity under the cursor. */
    internal static NativeSpellCursorClick Click(uint spellId, NativePickCandidate? target, bool rightButton)
    {
        switch (spellId) {
        case Resurrect or HealOther:
            return target is { Kind: NativeHoverKind.Player } ? NativeSpellCursorClick.Cast
                : rightButton ? NativeSpellCursorClick.Release : NativeSpellCursorClick.Continue;
        case Telekinesis:
            // DoTelekinesis: an object, else an item, else a monster; the hand returns either way.
            return target is { Kind: NativeHoverKind.Object or NativeHoverKind.Item or NativeHoverKind.Monster }
                ? NativeSpellCursorClick.Cast : NativeSpellCursorClick.Release;
        case TrapDisarm:
            // CURSOR_DISARM on an object: CMD_DISARMXY walks up, and ACTION_DISARM runs TryDisarm and then OperateObject, so
            // an object without a trap opens too. A right click only brings the hand back (RightMouseDown).
            return target is { Kind: NativeHoverKind.Object } && !rightButton ? NativeSpellCursorClick.ReleaseAndContinue : NativeSpellCursorClick.Release;
        default:
            return Targeted(spellId) ? NativeSpellCursorClick.CastAtCursor : NativeSpellCursorClick.Release;
        }
    }

    /**
     * TryIconCurs over a panel, where nothing in the world is selected. An item skill's left click belongs to the item
     * under it; the player cursors give a left click back to the panel.
     */
    internal static NativeSpellCursorClick PanelClick(uint spellId, bool rightButton) => spellId switch {
        _ when Targeted(spellId) => NativeSpellCursorClick.CastAtCursor,
        _ when NeedsInventory(spellId) && !rightButton => NativeSpellCursorClick.Continue,
        Resurrect or HealOther when !rightButton => NativeSpellCursorClick.ReleaseAndContinue,
        _ => NativeSpellCursorClick.Release,
    };
}
