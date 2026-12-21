using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    /** Native diablo.cpp closes quest text before handling Escape or a world click. */
    private bool TryDismissQuestText(InputEvent input, ClientAction? action = null)
        => (action == ClientAction.GameMenu || input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }
                || input is InputEventMouseButton click && NativeQuestTextScroll.ClickStops((int)click.ButtonIndex, click.Pressed))
            && hud?.TryDismissNativeDialogue() == true;

    // player_controls.cpp Interact offers dialogue before a controller attack.
    private bool BeginBoundAttack(int x, int y, bool controller)
        => TryTalkToQuestMonster(x, y)
            || BeginCombatTargetAttack(world?.CombatTargetEntityIdAt(new(x, y)), viaBinding: true, pad: controller);

    // CtrlUseItem in player_controls.cpp keeps nearby items, objects and travel targets actionable.
    private bool TrySelectControllerSecondary(Snapshot snapshot, PlayerSnapshot player, out Vector2I tile)
    {
        if (NearbyInteractionTile(player, secondary: true, out tile)) return true;
        if (AuthoritativeMonsterDialogueSelector.SelectAdjacent(snapshot, player) is { } target)
            QueueQuestMonsterDialogue(target.Tile.X, target.Tile.Y, target.Dialogue);
        return false;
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

    private bool TryTalkToQuestMonster(int x, int y)
    {
        if (AuthoritativeMonsterDialogueSelector.Select(model.Snapshot, model.PlayerEntityId, x, y) is not { } target)
            return false;
        QueueQuestMonsterDialogue(x, y, target);
        return true;
    }

    private void QueueQuestMonsterDialogue(int x, int y, AuthoritativeMonsterDialogueTarget target)
    {
        heldEntityAttack.Release();
        QueueInteractionAfterMove(new(x, y), new Command {
            TalkToQuestRequested = new TalkToQuestRequested {
                QuestId = target.QuestId,
                TargetEntityId = target.MonsterEntityId,
            },
        });
    }
}
