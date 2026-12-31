using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private (string Key, uint Id, CastSourceKind Kind)? readiedPointerSpell;
    // Shift+click on the readied-spell button sets _pRSpell to SpellID::Invalid until a spell is readied again.
    private bool readiedSpellCleared;
    // A readied level-0 spell (ZeroLevelReadiedSpell): shown greyed, never cast. Human Classic play only.
    private AuthoritativeSpellSource? zeroLevelReadied;
    // The spell a Classic cursor waits to cast, apart from the readied one (inventorySpell); null while Debug arms a spell.
    private AuthoritativeSpellSource? cursorSpell;

    /** Human play only (Main.NativeHud.cs HumanPlay); false when that part is absent, as for scripted runs. */
    private bool KeepsZeroLevelSpell()
    {
        var human = false;
        ObserveHumanPlay(ref human);
        return human;
    }

    partial void ObserveHumanPlay(ref bool human);

    /** The readied spell for casting and display; none after the Classic clear or while a level-0 spell is readied. */
    private AuthoritativeSpellSource? SelectedSpellSource(IReadOnlyList<AuthoritativeSpellSource> sources)
        => readiedSpellCleared || zeroLevelReadied is not null ? null : AuthoritativeSpellSourceSelector.Select(sources, selectedSpellSourceKey);

    /** CheckPanelInfo's Shift branch on the spell button: no readied spell. */
    private void ClearReadiedSpell()
    {
        ReadySpellSource(null, armLeftClick: false);
        selectedSpellSourceKey = null;
        readiedSpellCleared = true;
    }

    // RightMouseDown in diablo.cpp casts a readied spell, including over a monster.
    private void HandleRightWorldClick(Vector2I target)
    {
        var hadReadySpell = readiedPointerSpell is not null;
        if (hadReadySpell && ResolveReadiedPointerSpell(AuthoritativeSpellSourceSelector.GetSources(model.Snapshot)) is { } source
            && model.Snapshot?.Players.FirstOrDefault() is { } player) {
            Queue(new Command { CastRequested = CreateCastRequest(target, source,
                ResolveVisibleCastTargetEntityId(target, player, source.TargetingKind)) });
            return;
        }
        // CheckSpell refuses a level-0 spell; nothing is cast or attacked.
        if (zeroLevelReadied is not null) return;

        if (BeginCombatTargetAttack(world?.CombatTargetEntityIdAt(target))) return;
        if (!hadReadySpell && CreateCastRequest(target) is { } cast) Queue(new Command { CastRequested = cast });
        else hud?.SetStatus("No authoritative combat target at that tile.");
    }

    // Native CalcScrolls/EnsureValidReadiedSpell clears the spell when its last source is spent.
    private AuthoritativeSpellSource? ResolveReadiedPointerSpell(IReadOnlyList<AuthoritativeSpellSource> sources)
    {
        if (readiedPointerSpell is not { } ready) {
            zeroLevelReadied = null;
            return null;
        }
        AuthoritativeSpellSource? replacement = null;
        for (var i = 0; i < sources.Count; i++) {
            var source = sources[i];
            if (source.SpellId != ready.Id || source.Kind != ready.Kind) continue;
            if (source.Key == ready.Key) {
                zeroLevelReadied = null;
                return source;
            }
            replacement ??= source;
        }
        zeroLevelReadied = replacement is null
            ? ZeroLevelReadiedSpell.Retain(model.Snapshot?.Players.FirstOrDefault(), sources, ready.Id, ready.Kind,
                ClassicInterface && KeepsZeroLevelSpell())
            : null;
        if (replacement is null && zeroLevelReadied is null)
            ReadySpellSource(null, armLeftClick: false);
        return replacement;
    }

    private bool TryDisarmPointerSpell()
    {
        if (!spellSourceArmed) return false;
        spellSourceArmed = false;
        var remaining = ResolveReadiedPointerSpell(AuthoritativeSpellSourceSelector.GetSources(model.Snapshot));
        hud?.SetStatus(remaining is null ? "Left click walks again."
            : "Left click walks again; right click casts the readied spell.");
        return true;
    }

    private void ReadySpellSource(AuthoritativeSpellSource? source, bool armLeftClick)
    {
        selectedSpellSourceKey = source?.Key;
        zeroLevelReadied = null;
        cursorSpell = null;
        if (source is not null) readiedSpellCleared = false;
        readiedPointerSpell = source is null ? null : (source.Key, source.SpellId, source.Kind);
        spellSourceArmed = source is not null && armLeftClick;
        if (source is not null) {
            if (armLeftClick) hud?.ClearItemSelection();
            var hint = armLeftClick ? "left click casts; Escape walks" : "right click casts";
            hud?.SetStatus($"Selected {source.DisplayName} ({hint})");
        }
    }

    private CastRequested? CreateCastRequest(Vector2I target)
    {
        var source = SelectedSpellSource(AuthoritativeSpellSourceSelector.GetSources(model.Snapshot));
        if (source is null)
            return null;
        var player = model.Snapshot!.Players.First();
        return CreateCastRequest(
            target,
            source,
            ResolveVisibleCastTargetEntityId(target, player, source.TargetingKind));
    }

    private static CastRequested CreateCastRequest(
        Vector2I target,
        AuthoritativeSpellSource source,
        uint targetEntityId)
    {
        return new CastRequested {
            SpellId = source.SpellId,
            TargetEntityId = targetEntityId,
            TargetX = target.X,
            TargetY = target.Y,
            Source = source.Kind,
            SourceItem = source.SourceItem,
        };
    }

    private uint ResolveVisibleCastTargetEntityId(
        Vector2I target,
        PlayerSnapshot localPlayer,
        SpellTargetingKind targetingKind)
    {
        if (targetingKind == SpellTargetingKind.CombatEntity) {
            return AuthoritativeTargetSelector.SelectCombatTarget(
                model.Snapshot,
                localPlayer.EntityId,
                target.X,
                target.Y)
                ?? 0;
        }
        if (targetingKind == SpellTargetingKind.WorldEntity)
            return AuthoritativeTargetSelector.SelectWorldEntityTarget(
                model.Snapshot, localPlayer.EntityId, target.X, target.Y) ?? 0;
        if (targetingKind is SpellTargetingKind.Player
            or SpellTargetingKind.Unspecified) {
            return AuthoritativeTargetSelector.SelectRemotePlayerTarget(
                model.Snapshot,
                localPlayer.EntityId,
                target.X,
                target.Y,
                includeDead: true)
                ?? 0;
        }
        return 0;
    }
}
