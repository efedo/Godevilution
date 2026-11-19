using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    /** Native diablo.cpp closes quest text before handling Escape or a world click. */
    private bool TryDismissQuestText(InputEvent input, ClientAction? action = null)
        => (action == ClientAction.GameMenu || input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }
                or InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right, Pressed: true })
            && hud?.TryDismissNativeDialogue() == true;

    // player_controls.cpp Interact offers dialogue before a controller attack.
    private bool BeginBoundAttack(int x, int y, bool controller)
        => TryTalkToQuestMonster(x, y)
            || BeginCombatTargetAttack(world?.CombatTargetEntityIdAt(new(x, y)), viaBinding: true, pad: controller);

    private bool TryTalkToAdjacentQuestMonster(Snapshot snapshot, PlayerSnapshot player)
    {
        if (AuthoritativeMonsterDialogueSelector.SelectAdjacent(snapshot, player) is not { } target)
            return false;
        QueueQuestMonsterDialogue(target.Tile.X, target.Tile.Y, target.Dialogue);
        return true;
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
