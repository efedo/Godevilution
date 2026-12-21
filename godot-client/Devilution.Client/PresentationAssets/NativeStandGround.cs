using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal enum NativeStandGroundClick { None, AttackMonster, BreakObject, AttackCell }

/**
 * LeftMouseCmd (diablo.cpp) with Shift held outside town: the click never walks or picks up. A monster under the
 * cursor is attacked, a breakable object next to the player is broken, and anything else is an attack toward the
 * cursor tile (CMD_SATTACKXY / CMD_RATTACKXY). RepeatPlayerAction repeats that attack while the button stays down.
 */
internal static class NativeStandGround
{
    internal static NativeStandGroundClick Resolve(bool shift, bool town, bool spellArmed, uint? monster, uint? breakableNear)
    {
        if (!shift || town || spellArmed) return NativeStandGroundClick.None;
        if (monster is not null) return NativeStandGroundClick.AttackMonster;
        return breakableNear is not null ? NativeStandGroundClick.BreakObject : NativeStandGroundClick.AttackCell;
    }

    /** bNear: WalkingDistance below 2. */
    internal static bool Near(int playerX, int playerY, int x, int y) => Math.Max(Math.Abs(playerX - x), Math.Abs(playerY - y)) < 2;

    /** RepeatPlayerAction: the button is still down and the player can take a new action. */
    internal static bool RepeatDue(bool buttonHeld, PlayerCombatMode mode, int pendingCommands)
        => buttonHeld && pendingCommands == 0 && mode == PlayerCombatMode.Stand;

    internal static AttackRequested CellAttack(int x, int y) => new() { TargetCell = true, TargetX = x, TargetY = y };
}
