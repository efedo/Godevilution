using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private enum NativeMonsterHitReaction { None, StartHit, MonsterMelee, Missile, ResistedMissile }

    private static NativeMonsterHitReaction MissileHitReaction(int resistance)
        => resistance >= 100 ? NativeMonsterHitReaction.None
            : resistance > 0 ? NativeMonsterHitReaction.ResistedMissile : NativeMonsterHitReaction.Missile;

    // MonsterMHit returns after tryLiftGargoyle: neither damage nor Hit sound follows the hit roll.
    private bool TryWakeNativeMissileGargoyle(AuthoritativeCombatTarget target)
        => OwnsNativeMonsterTiming(target) && UsesNativeAi(target, "Gargoyle") && IsNativeGargoyleWakePending(target) && ConsumeNativeGargoyleWake(target);

    private static bool IsNativeGolem(AuthoritativeCombatTarget target)
        => target.NativeInitialization?.Binding.NativeTypeId == 109 || target.NativeAi == "Golem";

    private static bool StartsNativeHit(AuthoritativeCombatTarget target, NativeMonsterHitReaction reaction)
        => reaction is NativeMonsterHitReaction.StartHit or NativeMonsterHitReaction.MonsterMelee
            || reaction == NativeMonsterHitReaction.Missile && !IsNativeGolem(target);

    /** monsters.cpp IsHardHit takes unsigned Q6 damage; Sneak bodies always enter recovery. */
    private bool IsNativeHardHit(AuthoritativeCombatTarget target, int damageQ6)
        => target.NativeInitialization?.Binding.NativeTypeId is >= 29 and <= 32
            || target.NativeInitialization is null && target.NativeAi is "Sneak" or "Stalker" or "Unseen" or "IllWeav"
            || (unchecked((uint)damageQ6) >> 6) >= (uint)(GetEffectiveMonsterLevel(target) + 3);

    /** Monster::startHit/playEffect: choose a variant before hard-hit side effects, even muted or petrified. */
    private void StartNativeMonsterHit(AuthoritativeCombatTarget target, AuthoritativePlayerState player,
        int damageQ6, NativeMonsterHitReaction reaction, bool nativeTrap)
    {
        if (!(nativeTrap || OwnsNativeMonsterTiming(target))
            || reaction == NativeMonsterHitReaction.None
            || reaction == NativeMonsterHitReaction.Missile && IsNativeGolem(target)) return;
        world.PlayNativeMonsterSound(target, "hit", random.GenerateRnd(2));
        if (!StartsNativeHit(target, reaction) || !IsNativeHardHit(target, damageQ6)) return;
        var type = target.NativeInitialization?.Binding.NativeTypeId;
        if (type == 39) {
            if (!target.IsPetrified) TeleportNativeBlinkAfterHit(target,
                nativeTrap || reaction == NativeMonsterHitReaction.MonsterMelee
                    ? SelectNativeEnemy(target, activePlayers) ?? player : player);
        } else if (type is >= 16 and <= 19) {
            target.ClearScavengerHealing();
            if (target.NativeAiVars is { } vars)
                target.RestoreNativeAiVars(vars with { Goal = NativeNormalGoal, GoalVar1 = 0, GoalVar2 = 0 });
        }
    }

    /** monsters.cpp GetTeleportTile/Teleport: two choices, native scan order, tile markers and hazard safety. */
    private void TeleportNativeBlinkAfterHit(AuthoritativeCombatTarget target, AuthoritativePlayerState enemy)
    {
        var rx = random.RandomIntLessThan(2) == 0 ? -1 : 1;
        var ry = random.RandomIntLessThan(2) == 0 ? -1 : 1;
        for (var j = -1; j <= 1; j++) {
            for (var k = -1; k < 1; k++) {
                if (j == 0 && k == 0) continue;
                var x = enemy.FuturePositionX + rx * j;
                var y = enemy.FuturePositionY + ry * k;
                if ((uint)x >= 112 || (uint)y >= 112 || x == target.PositionX || y == target.PositionY
                    || world.HasNativeActorMarker(target.LevelId, x, y, activePlayers)
                    || !world.IsNativeMonsterTileWalkable(target.LevelId, x, y)
                    || !NativeChargeTileSafe(target, x, y)) continue;
                target.PositionX = x; target.PositionY = y;
                target.CancelMovement();
                target.RestoreDirection(GetDirection(x, y, enemy.FuturePositionX, enemy.FuturePositionY));
                return;
            }
        }
    }
}
