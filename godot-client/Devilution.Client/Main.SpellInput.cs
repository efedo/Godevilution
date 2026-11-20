using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private (string Key, uint Id, CastSourceKind Kind)? readiedPointerSpell;

    // RightMouseDown in diablo.cpp casts a readied spell, including over a monster.
    private void HandleRightWorldClick(Vector2I target)
    {
        if (readiedPointerSpell is { } ready) {
            var sources = AuthoritativeSpellSourceSelector.GetSources(model.Snapshot);
            var source = sources.FirstOrDefault(candidate => candidate.Key == ready.Key)
                ?? sources.FirstOrDefault(candidate => candidate.SpellId == ready.Id && candidate.Kind == ready.Kind);
            if (source is not null && model.Snapshot?.Players.FirstOrDefault() is { } player) {
                Queue(new Command { CastRequested = CreateCastRequest(target, source,
                    ResolveVisibleCastTargetEntityId(target, player, source.TargetingKind)) });
            } else {
                hud?.SetStatus("The readied spell is no longer available.");
            }
            return;
        }

        if (BeginCombatTargetAttack(world?.CombatTargetEntityIdAt(target))) return;
        if (CreateCastRequest(target) is { } cast) Queue(new Command { CastRequested = cast });
        else hud?.SetStatus("No authoritative combat target at that tile.");
    }

    private void ReadySpellSource(AuthoritativeSpellSource? source, bool armLeftClick)
    {
        selectedSpellSourceKey = source?.Key;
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
        var source = AuthoritativeSpellSourceSelector.Select(
            AuthoritativeSpellSourceSelector.GetSources(model.Snapshot),
            selectedSpellSourceKey);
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
