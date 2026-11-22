namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private bool UsesNativeLeoric(AuthoritativeCombatTarget target)
        => target.NativeInitialization?.Binding is { NativeTypeId: 50, NativeUniqueId: 1 }
            && (world.NativeSetLevel(target.LevelId)?.Dungeon.Rule.Id == 1
                || target.LevelId == 3 && world.NativeCampaign is {
                    SetLevelsEnabled: true, Mode: Devilution.Domain.NativeQuestMode.Multiplayer,
                });

    private bool IsNativeSetSkeletonEmerging(AuthoritativeCombatTarget target)
        => world.NativeSetLevel(target.LevelId)?.Dungeon.Rule.Id == 1
            && target.NativeMeleeCursor is { SpecialStand: true }
            && target.NativeInitialization is { } data
            && AuthoritativeCathedralRawMonsterDefinition.IsSkeletonType(data.Binding.NativeTypeId);

    // monsters.cpp LeoricAi: the action roll precedes roundwalk and the summon
    // branch wins even if the chosen tile is blocked or the roster is full.
    private void NativeLeoricAi(NativeRangedAiContext context)
    {
        var monster = context.Target;
        if (!IsNativeStanding(context) || monster.ActiveForTicks == 0) return;
        var direction = context.LastDirection;
        var tomb = world.NativeSetLevel(monster.LevelId);
        if (monster.ActiveForTicks < NativeFullActiveWindow) {
            if (tomb is null) NativeMonstCheckDoors(context);
            else world.OpenSetLevelDoorsForMonster(monster);
        }
        var roll = random.GenerateRnd(100);
        var distance = context.Distance;
        if (distance >= 2 && monster.ActiveForTicks == NativeFullActiveWindow && context.SameTransparencyRegion) {
            if (context.Vars.Goal == NativeMoveGoal || distance >= 3 && random.FlipCoin(4)) {
                if (context.Vars.Goal != NativeMoveGoal)
                    context.Vars = context.Vars with { Goal = NativeMoveGoal, GoalVar1 = 0, GoalVar2 = random.GenerateRnd(2) };
                var moves = context.Vars.GoalVar1;
                context.Vars = context.Vars with { GoalVar1 = Math.Min(short.MaxValue, moves + 1) };
                if (moves >= 2 * distance && NativeIsDirOk(context, direction) || !context.SameTransparencyRegion)
                    context.Vars = context.Vars with { Goal = NativeNormalGoal };
                else {
                    NativeRoundWalk(context, direction);
                    if (!monster.IsMoving) NativeAiDelay(context, random.GenerateRnd(10) + 10);
                }
            }
        } else
            context.Vars = context.Vars with { Goal = NativeNormalGoal };

        if (context.Vars.Goal == NativeNormalGoal) {
            if (tomb is not null && (distance >= 3 && roll < monster.Intelligence * 4 + 35 || roll < 6)
                && world.HasMissileLineOfSight(monster.LevelId, monster.PositionX, monster.PositionY, context.EnemyX, context.EnemyY)) {
                TrySummonLeoricSkeleton(context, direction, tomb);
            } else if (distance >= 2) {
                roll = random.GenerateRnd(100);
                if (roll >= monster.Intelligence + 25
                    && (!IsNativeMoveMode(context.Vars.Var1) || context.Vars.Var2 != 0 || roll >= monster.Intelligence + 75))
                    NativeAiDelay(context, random.GenerateRnd(10) + 10);
                else NativeRandomWalk(context, direction);
            } else if (roll < monster.Intelligence + 20) {
                monster.RestoreDirection(direction);
                BeginNativeMelee(monster);
            }
        }
        if (IsNativeStanding(context)) monster.RestoreDirection(direction);
    }

    // GetRandomSkeletonTypeIndex draws only from the loaded DUN bestiary.
    private void TrySummonLeoricSkeleton(NativeRangedAiContext context, int direction, NativeSetLevelBuild map)
    {
        var monster = context.Target;
        var (dx, dy) = DirectionDisplacements[direction];
        var tile = new AuthoritativeCathedralPopulationPoint(monster.PositionX + dx, monster.PositionY + dy);
        if (!world.IsWalkable(monster.LevelId, tile.X, tile.Y)
            || world.IsOccupied(monster.LevelId, tile.X, tile.Y, context.Players)) return;

        var occupied = world.CombatTargets.Values.Where(value => value.LevelId == monster.LevelId)
            .Select(value => value.NativeInitialization!.Binding.NativeSlot).ToHashSet();
        var slot = Enumerable.Range(4, AuthoritativeCathedralPopulationParameters.MonsterCapacity - 4)
            .FirstOrDefault(value => !occupied.Contains(value));
        if (slot == 0) return;
        if (map.SkeletonTypes.Count > 0) {
            var type = map.SkeletonTypes[random.GenerateRnd(map.SkeletonTypes.Count)];
            var prototype = map.Monsters.First(value => value.NativeInitialization?.Binding.NativeTypeId == type.NativeType);
            var entity = AllocateMonsterEntityId(context.Players);
            var summoned = AuthoritativeCathedralMonsterRuntimeAdapter.CreateSetLevelSkeleton(prototype, type,
                world.NativeItemRuntime!.Profile.MonsterCatalog, random, slot, entity, tile, direction, monsterTypes);
            world.CombatTargets.Add(entity, summoned);
        }
        monster.RestoreDirection(direction);
        monster.RestoreNativeMeleeCursor(new(0, 0) { SpecialStand = true });
    }
}
