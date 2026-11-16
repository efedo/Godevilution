namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private const int NativeChargeMode = 14;

    /** legacy-native/game/monsters/monsters.cpp SnakeAi. */
    private void NativeSnakeAi(NativeRangedAiContext context)
    {
        var monster = context.Target;
        if (monster.ActiveForTicks == 0) return;
        ReadOnlySpan<int> pattern = [1, 1, 0, -1, -1, 0];
        var md = context.LastDirection;
        monster.RestoreDirection(md);
        var distance = context.Distance;
        if (distance >= 2) {
            if (distance < 3 && NativeSnakeLineClear(context) && context.Vars.Var1 != NativeChargeMode) {
                CreateNativeSnakeCharge(context);
            } else if (context.Vars.Var1 == NativeDelayMode || random.GenerateRnd(100) >= 35 - 2 * monster.Intelligence) {
                var turn = pattern[context.Vars.GoalVar1 % pattern.Length];
                if (turn == -1) md = NativeLeft(md);
                else if (turn == 1) md = NativeRight(md);
                context.Vars = context.Vars with { GoalVar1 = (context.Vars.GoalVar1 + 1) % pattern.Length };
                var targetDirection = context.Vars.GoalVar2;
                if (md != targetDirection) {
                    var drift = (md - targetDirection + 8) % 8;
                    if (drift < 4) md = NativeRight(targetDirection);
                    else if (drift > 4) md = NativeLeft(targetDirection);
                    context.Vars = context.Vars with { GoalVar2 = md };
                }
                if (!NativeWalk(context, md)) NativeRandomWalk2(context, monster.Direction);
            } else {
                NativeAiDelay(context, 15 - monster.Intelligence + random.GenerateRnd(10));
            }
        } else {
            if (context.Vars.Var1 is NativeDelayMode or NativeChargeMode
                || random.GenerateRnd(100) < monster.Intelligence + 20) {
                BeginNativeMelee(monster);
                monster.RestoreDirection(context.EnemyDirection);
            } else {
                NativeAiDelay(context, 10 - monster.Intelligence + random.GenerateRnd(10));
            }
        }
    }

    /** legacy-native/game/monsters/monsters.cpp RandomWalk2: the coin is drawn even if straight is available. */
    private bool NativeRandomWalk2(NativeRangedAiContext context, int direction)
    {
        var straight = NativeIsDirOk(context, direction);
        var rightFirst = random.FlipCoin(2);
        if (straight) return NativeWalk(context, direction);
        return NativeWalk(context, rightFirst ? NativeRight(direction) : NativeLeft(direction))
            || NativeWalk(context, rightFirst ? NativeLeft(direction) : NativeRight(direction));
    }

    /** monsters.cpp SnakeAi -> LineClear(IsTileAvailable): normalized tie-breaking; endpoints never block success. */
    private bool NativeSnakeLineClear(NativeRangedAiContext context)
        => Devilution.Engine.DeterministicGridLineTraversal.HasNativeLineClear(context.Target.PositionX, context.Target.PositionY,
            context.EnemyX, context.EnemyY, (x, y) => x == context.EnemyX && y == context.EnemyY
                || NativeChargeTileAvailable(context.Target, x, y, context.Players));

    /** monsters.cpp MegaAi -> LineClearMissile: BlockMissile terrain only, with the same native endpoint rule. */
    private bool NativeMegaLineClear(NativeRangedAiContext context)
        => Devilution.Engine.DeterministicGridLineTraversal.HasNativeLineClear(context.Target.PositionX, context.Target.PositionY,
            context.EnemyX, context.EnemyY, (x, y) => x == context.EnemyX && y == context.EnemyY
                || !world.IsMissileGeometryBlocked(context.Target.LevelId, x, y));

    /** legacy-native/game/monsters/monsters.cpp SkeletonAi, also MegaAi's distance >= 5 branch. */
    private void NativeSkeletonAi(NativeRangedAiContext context)
    {
        var monster = context.Target;
        if (monster.ActiveForTicks == 0) return;
        var md = context.LastDirection;
        monster.RestoreDirection(md);
        if (context.Distance >= 2) {
            if (context.Vars.Var1 == NativeDelayMode || random.GenerateRnd(100) >= 35 - 4 * monster.Intelligence)
                NativeRandomWalk(context, md);
            else NativeAiDelay(context, 15 - 2 * monster.Intelligence + random.GenerateRnd(10));
        } else {
            if (context.Vars.Var1 == NativeDelayMode || random.GenerateRnd(100) < 2 * monster.Intelligence + 20) {
                BeginNativeMelee(monster);
                monster.RestoreDirection(context.EnemyDirection);
            } else NativeAiDelay(context, 2 * (5 - monster.Intelligence) + random.GenerateRnd(10));
        }
    }

    /** legacy-native/game/monsters/monsters.cpp MegaAi. */
    private void NativeMegaAi(NativeRangedAiContext context)
    {
        var distance = context.Distance;
        if (distance >= 5) { NativeSkeletonAi(context); return; }
        var monster = context.Target;
        if (monster.ActiveForTicks == 0) return;
        var md = context.LastDirection;
        if (monster.ActiveForTicks < NativeFullActiveWindow) NativeMonstCheckDoors(context);
        var v = random.GenerateRnd(100);
        if (distance >= 2 && monster.ActiveForTicks == NativeFullActiveWindow && context.SameTransparencyRegion) {
            if (context.Vars.Goal == NativeMoveGoal || distance >= 3) {
                if (context.Vars.Goal != NativeMoveGoal)
                    context.Vars = context.Vars with { GoalVar1 = 0, GoalVar2 = random.GenerateRnd(2) };
                context.Vars = context.Vars with { Goal = NativeMoveGoal, GoalVar3 = 4 };
                var goalVar1 = context.Vars.GoalVar1;
                context.Vars = context.Vars with { GoalVar1 = Math.Min(short.MaxValue, goalVar1 + 1) };
                if (goalVar1 < 2 * distance || !NativeIsDirOk(context, md)) {
                    if (v < 5 * (monster.Intelligence + 16)) NativeRoundWalk(context, md);
                } else context.Vars = context.Vars with { Goal = NativeNormalGoal };
            }
        } else context.Vars = context.Vars with { Goal = NativeNormalGoal };
        if (context.Vars.Goal == NativeNormalGoal) {
            if ((distance >= 3 && v < 5 * (monster.Intelligence + 2)
                    || v < 5 * (monster.Intelligence + 1) || context.Vars.GoalVar3 == 4)
                && NativeMegaLineClear(context)) {
                StartNativeRangedAttack(context, "InfernoControl", 0, special: true);
            } else if (distance >= 2) {
                v = random.GenerateRnd(100);
                if (v < 2 * (5 * monster.Intelligence + 25)
                    || IsNativeMoveMode(context.Vars.Var1) && context.Vars.Var2 == 0 && v < 2 * (5 * monster.Intelligence + 40))
                    NativeRandomWalk(context, md);
            } else if (random.GenerateRnd(100) < 10 * (monster.Intelligence + 4)) {
                monster.RestoreDirection(md);
                if (random.FlipCoin(2)) StartNativeRangedAttack(context, "InfernoControl", 0, special: true);
                else { BeginNativeMelee(monster); monster.RestoreDirection(context.EnemyDirection); }
            }
            context.Vars = context.Vars with { GoalVar3 = 1 };
        }
        if (IsNativeStanding(context)) NativeAiDelay(context, random.GenerateRnd(10) + 5);
    }
    /** objects.cpp MonstCheckDoors: every closed neighbouring door, in native direction order; never closes open/blocked doors. */
    private void NativeMonstCheckDoors(NativeRangedAiContext context) => NativeMonstCheckDoors(context.Target, context.Players);

    private void NativeMonstCheckDoors(AuthoritativeCombatTarget monster, IReadOnlyList<AuthoritativePlayerState> players)
    {
        ReadOnlySpan<int> directions = [5, 1, 4, 6, 0, 2, 3, 7];
        foreach (var direction in directions) {
            var offset = DirectionDisplacements[direction];
            foreach (var value in world.Objects.Values) {
                if (value.LevelId != monster.LevelId || value.Activated || value.Destroyed
                    || value.PositionX != monster.PositionX + offset.X || value.PositionY != monster.PositionY + offset.Y) continue;
                if (value.NativeObjectId is 1 or 2 && value.CathedralDoor is { Status: AuthoritativeCathedralDoorStatus.Closed })
                    world.TryOperateCathedralDoor(value.EntityId, players);
                else if (value.NativeObjectId is 42 or 43 or 74 or 75
                    && world.TryGetNativeCatacombsDoorState(value.EntityId, out var door)
                    && door.Status == AuthoritativeCatacombsDoorStatus.Closed)
                    world.TryOperateNativeCatacombsDoor(value.EntityId, players);
                break; // Native FindObjectAtPosition returns one object, not every entity at that position.
            }
        }
    }
}
