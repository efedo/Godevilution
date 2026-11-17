namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    /** monsters.cpp IsTileAccessible/IsTileAvailable: the same dPlayer/dMonster membership as BuildNativeActorRefs, without grids per probe. */
    internal bool HasNativeActorMarker(uint levelId, int x, int y, IReadOnlyList<AuthoritativePlayerState> players)
    {
        foreach (var monster in CombatTargets.Values)
            if (monster.LevelId == levelId && (monster.HitPointsQ6 > 0 || monster.DeathTicksRemaining > 0 || monster.IsPetrified)
                && (monster.PositionX == x && monster.PositionY == y
                    || monster.IsMoving && monster.FuturePositionX == x && monster.FuturePositionY == y)) return true;
        for (var i = 0; i < players.Count; i++) {
            var player = players[i];
            if (player.LevelId == levelId && player.Life > 0
                && (player.PositionX == x && player.PositionY == y
                    || player.IsMoving && player.FuturePositionX == x && player.FuturePositionY == y)) return true;
        }
        return false;
    }

    /** tile_properties.cpp IsTileWalkable: object solidity is separate from actor markers; ignoreDoors bypasses the door's SOL tile. */
    internal bool IsNativeMonsterTileWalkable(uint levelId, int x, int y, bool ignoreDoors = false)
    {
        if (!ContainsPosition(levelId, x, y)) return false;
        if (NativePopulationForLevel(levelId) is { } owner && owner.ObjectEntityAt(x, y) is { } entityId) {
            var value = Objects[entityId];
            if (ignoreDoors && value.NativeObjectId is 1 or 2 or 42 or 43 or 74 or 75) return true;
            if (owner.ObjectIsSolid(entityId) && !IsNativeBarrelBroken(entityId)) return false;
        } else {
            foreach (var value in Objects.Values) {
                if (value.LevelId != levelId || !NativeObjectCollision.Contains(value.NativeObjectId,
                    value.PositionX, value.PositionY, x, y)) continue;
                if (ignoreDoors && value.NativeObjectId is 1 or 2 or 42 or 43 or 74 or 75) return true;
                if (value.Solid && !value.Destroyed) return false;
                break;
            }
        }
        return IsWalkable(levelId, x, y);
    }
}
