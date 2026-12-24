using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Native Shift stand-ground: Shift+left click attacks in place and repeats while the button is held. */
public partial class Main
{
    private bool heldCellAttack;

    private bool StandGroundHeld => clientBindings.HeldKey(Key.Shift) || clientBindings.Held(ClientAction.StandGround);

    private bool TryStandGroundClick(PlayerSnapshot? player, Vector2 pointer, Vector2I target)
    {
        heldCellAttack = false;
        if (player is null) return false;
        var tile = ResolveNativeWorldClickTile(pointer, target);
        var monster = AuthoritativeTargetSelector.SelectMonsterTarget(model.Snapshot, player.EntityId, tile.X, tile.Y);
        var barrel = AuthoritativeObjectSelector.SelectNativeMeleeBarrelAt(model.Snapshot, tile.X, tile.Y, player.EntityId) is { } breakable
            && NativeStandGround.Near(player.PositionX, player.PositionY, tile.X, tile.Y) ? breakable.EntityId : (uint?)null;
        var action = NativeStandGround.Resolve(StandGroundHeld, player.LevelId == 0, spellSourceArmed, monster, barrel);
        if (action == NativeStandGroundClick.None) return false;
        var cell = new Vector2I(tile.X, tile.Y);
        world?.SetTargetPreview(cell);
        heldMouseWalk = false;
        switch (action) {
            case NativeStandGroundClick.AttackMonster:
                if (!TryTalkToQuestMonster(cell.X, cell.Y)) QueuePrimaryWorldAttack(monster!.Value);
                break;
            case NativeStandGroundClick.BreakObject:
                QueuePrimaryWorldAttack(barrel!.Value);
                break;
            default:
                heldEntityAttack.Reset();
                Queue(new Command { AttackRequested = NativeStandGround.CellAttack(cell.X, cell.Y) });
                heldCellAttack = true;
                break;
        }
        return true;
    }

    /** RepeatPlayerAction for PlayerActionType::Attack: attack toward the current cursor tile while the button is held. */
    private bool UpdateHeldCellAttack(PlayerSnapshot player)
    {
        if (!heldCellAttack) return false;
        var held = Input.IsMouseButtonPressed(MouseButton.Left);
        if (!held || player.LevelId == 0) {
            heldCellAttack = false;
            return false;
        }
        if (!NativeStandGround.RepeatDue(held, player.CombatMode, client?.PendingCommandCount ?? 1) || world is null) return true;
        var cursor = PointerPosition(GetViewport());
        if (!IsWorldPointer(cursor)) return true;
        var tile = ResolveNativeWorldClickTile(cursor, world.ScreenToTile(cursor));
        Queue(new Command { AttackRequested = NativeStandGround.CellAttack(tile.X, tile.Y) });
        return true;
    }
}
