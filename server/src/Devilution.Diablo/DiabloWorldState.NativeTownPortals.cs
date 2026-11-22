namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    /** missiles.cpp AddTownPortal: dMonster is intentionally absent from the placement predicate. */
    internal bool CanPlaceNativeTownPortal(uint level, int x, int y, IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!ContainsPosition(level, x, y) || !IsWalkable(level, x, y) || IsMissileGeometryBlocked(level, x, y)) return false;
        var owner = NativePopulationForLevel(level);
        if (owner is not null ? owner.ObjectEntityAt(x, y) is not null
            : Objects.Values.Any(value => value.LevelId == level && NativeObjectCollision.Contains(value.NativeObjectId, value.PositionX, value.PositionY, x, y))) return false;
        if (players.Any(player => player.LevelId == level && player.Life > 0
            && (player.PositionX == x && player.PositionY == y || player.IsMoving && player.FuturePositionX == x && player.FuturePositionY == y))) return false;
        if (World?.WarpTargets.Any(trigger => trigger.SourceLevelId == level
            && Math.Max(Math.Abs((long)trigger.TriggerX - x), Math.Abs((long)trigger.TriggerY - y)) < 2) == true) return false;
        if (Portals.Values.Any(portal => portal.RemainingTicks > 0 && portal.SourceLevelId == level
            && portal.SourcePositionX == x && portal.SourcePositionY == y)) return false;
        // These process functions emit other missiles without calling PutMissile on the controller.
        return !Projectiles.Values.Any(missile => missile.LevelId == level && missile.RemainingTicks > 0
            && missile.PositionX == x && missile.PositionY == y && missile.Behavior is not (
                AuthoritativeProjectileBehavior.Lightning or AuthoritativeProjectileBehavior.ChainLightningController
                or AuthoritativeProjectileBehavior.ChainLightningBolt or AuthoritativeProjectileBehavior.FireWallController
                or AuthoritativeProjectileBehavior.FlameWaveController or AuthoritativeProjectileBehavior.InfernoController
                or AuthoritativeProjectileBehavior.LightningWallController or AuthoritativeProjectileBehavior.NovaController
                or AuthoritativeProjectileBehavior.ApocalypseController)
            && (missile.Behavior != AuthoritativeProjectileBehavior.StoneCurse || missile.Phase == AuthoritativeProjectilePhase.Impact));
    }

    /** players.cpp positionIsAvailable differs from monster pathing: a positive, dying monster marker is available. */
    internal bool IsNativePlayerPositionAvailable(uint level, int x, int y, IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!IsNativeMonsterTileWalkable(level, x, y) || IsNativeTownOccupied(level, x, y)) return false;
        foreach (var monster in CombatTargets.Values)
            if (Devilution.Shared.LevelMembership.IsOnLevel(monster.LevelId, level)
                && (monster.HitPointsQ6 >= 64 && monster.PositionX == x && monster.PositionY == y
                    || monster.IsMoving && monster.FuturePositionX == x && monster.FuturePositionY == y)) return false;
        foreach (var player in players)
            if (player.LevelId == level && player.Life >= 64
                && (player.PositionX == x && player.PositionY == y
                    || player.IsMoving && player.FuturePositionX == x && player.FuturePositionY == y)) return false;
        return true;
    }
}
