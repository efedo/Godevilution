namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** Unique overrides such as Nightwing retain their admitted effective AI. */
    private static bool HasDifferentCatacombsEffectiveAi(AuthoritativeCombatTarget target, string nativeAi)
        => target.NativeInitialization is { IsDungeonMonster: true }
            && target.NativeAi != nativeAi;

    private bool OwnsNativeMonsterTiming(AuthoritativeCombatTarget target)
        => world.OwnsNativePopulationLevel(target.LevelId)
            || target.NativeInitialization is { IsDungeonMonster: true }
            || target.NativeInitialization is not null && world.NativeSetLevel(target.LevelId) is not null;

    private bool IsNativeGargoyleWakePending(AuthoritativeCombatTarget target)
        => world.NativeMonsterPhase(target.EntityId)?.State
                == AuthoritativeNativeMonsterPhaseState.Frozen
            || target.GargoyleSpecialActive;

    /** The C2 statue lock is independent of the older generic Gargoyle healing flag. */
    private bool ConsumeNativeGargoyleWake(AuthoritativeCombatTarget target)
    {
        if (world.TryWakeNativeCatacombsGargoyle(target)) return true;
        if (!target.GargoyleSpecialActive) return false;
        target.GargoyleSpecialActive = false;
        // Monster::tryLiftGargoyle changes a held Heal into SpecialMeleeAttack,
        // preserving its current frame; the waking hit itself deals no damage.
        if (target.NativeMeleeCursor is { Healing: true } cursor)
            target.RestoreNativeMeleeCursor(cursor with { Healing = false, UsesSpecialAttack = true });
        return true;
    }

    private bool AdvanceNativeCatacombsGargoyle(
        AuthoritativeCombatTarget target, IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!world.HasNativeMonsterPhase(target.EntityId)) return false;
        var enemy = players.Where(player => player.Life > 0 && player.LevelId == target.LevelId)
            .OrderBy(player => player.EntityId).FirstOrDefault();
        if (enemy is not null) {
            var distance = Math.Max(Math.Abs(target.PositionX - enemy.FuturePositionX),
                Math.Abs(target.PositionY - enemy.FuturePositionY));
            world.TryWakeNativeCatacombsGargoyleByProximity(target, distance, target.Intelligence + 2);
        }
        var suppressAi = world.AdvanceNativeCatacombsGargoyle(target);
        if (world.NativeMonsterPhase(target.EntityId)?.State
            == AuthoritativeNativeMonsterPhaseState.Completed)
            ApplyNativeCatacombsGroupUnityAfterModeCompletion(target);
        return suppressAi || target.ActiveForTicks == 0;
    }

    /** monsters.cpp GargoyleAi, retaining Retreat even when passive regeneration crosses half life. */
    private void NativeGargoyleAi(NativeRangedAiContext context)
    {
        var monster = context.Target;
        if (monster.ActiveForTicks == 0) return;
        if (monster.GargoyleSpecialActive) {
            if (context.Distance < monster.Intelligence + 2) monster.GargoyleSpecialActive = false;
            return;
        }
        if (monster.HitPointsQ6 < monster.MaxHitPointsQ6 / 2)
            context.Vars = context.Vars with { Goal = NativeRetreatGoal };
        if (context.Vars.Goal == NativeRetreatGoal) {
            if (context.Distance >= monster.Intelligence + 2) {
                // StartHeal retains native var1 in Q6, reverses Special, then holds zero.
                var rate = monster.MaxHitPointsQ6 / (16 * (random.GenerateRnd(5) + 4));
                context.Vars = context.Vars with { Goal = NativeNormalGoal, Var1 = rate };
                monster.RestoreNativeAiVars(context.Vars);
                monster.ClearNativePresentationCursor();
                monster.RestoreNativeMeleeCursor(new(monster.NativeInitialization!.NativeSpecialAttackFrameCount - 1, 0) { Healing = true });
                return;
            }
            if (!NativeRandomWalk(context, Opposite(context.EnemyDirection)))
                context.Vars = context.Vars with { Goal = NativeNormalGoal };
        }
        NativeGargoyleAvoidance(context);
    }

    /** monsters.cpp AiAvoidance; native owners use var1/var2 rather than the authored displacement bands. */
    private void NativeGargoyleAvoidance(NativeRangedAiContext context)
    {
        var monster = context.Target;
        if (!IsNativeStanding(monster) || monster.ActiveForTicks == 0) return;
        var md = context.LastDirection;
        if (monster.ActiveForTicks < NativeFullActiveWindow) NativeMonstCheckDoors(context);
        var v = random.GenerateRnd(100);
        var distance = context.Distance;
        if (distance >= 2 && monster.ActiveForTicks == NativeFullActiveWindow && context.SameTransparencyRegion) {
            if (context.Vars.Goal == NativeMoveGoal || distance >= 4 && random.FlipCoin(4)) {
                if (context.Vars.Goal != NativeMoveGoal)
                    context.Vars = context.Vars with { GoalVar1 = 0, GoalVar2 = random.GenerateRnd(2) };
                var count = context.Vars.GoalVar1;
                context.Vars = context.Vars with { Goal = NativeMoveGoal, GoalVar1 = Math.Min(short.MaxValue, count + 1) };
                if (count >= 2 * distance && NativeIsDirOk(context, md) || !context.SameTransparencyRegion)
                    context.Vars = context.Vars with { Goal = NativeNormalGoal };
                else {
                    NativeRoundWalk(context, md);
                    if (!monster.IsMoving) NativeAiDelay(context, random.GenerateRnd(10) + 10);
                }
            }
        } else context.Vars = context.Vars with { Goal = NativeNormalGoal };
        if (context.Vars.Goal == NativeNormalGoal) {
            if (distance >= 2) {
                if (context.Vars.Var2 > 20 && v < 2 * monster.Intelligence + 28
                    || IsNativeMoveMode(context.Vars.Var1) && context.Vars.Var2 == 0 && v < 2 * monster.Intelligence + 78)
                    NativeRandomWalk(context, md);
            } else if (v < 2 * monster.Intelligence + 23) {
                monster.RestoreDirection(md);
                BeginNativeMelee(monster);
            }
        }
        // checkStandAnimationIsLoaded also faces the last tile when no action starts.
        if (IsNativeStanding(monster)) monster.RestoreDirection(md);
    }

    /** monsters.cpp MonsterHeal and ProcessMonsters' reverse/held animation pass. */
    private void AdvanceNativeGargoyleHealing(AuthoritativeCombatTarget monster,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var cursor = monster.NativeMeleeCursor!;
        if (cursor.FrameIndex == 0) {
            monster.GargoyleSpecialActive = true;
            var healing = monster.ApplyHealingQ6(monster.NativeAiVars!.Var1);
            if (healing > 0 && players.FirstOrDefault(p => p.LevelId == monster.LevelId) is { } recipient)
                events.Add(new(recipient, new(DiabloGameplayEventKind.Healing, monster.EntityId, monster.EntityId, healing >> 6) {
                    AmountQ6 = healing,
                }));
            if (monster.HitPointsQ6 == monster.MaxHitPointsQ6) {
                monster.GargoyleSpecialActive = false;
                monster.RestoreNativeMeleeCursor(new(0, 0) { UsesSpecialAttack = true });
                _ = AdvanceNativeMelee(monster); // Unfolds on this same animation pass.
            }
            return;
        }
        var counter = cursor.TickCounter + 1;
        var advance = counter >= Math.Max(1, monster.NativeInitialization!.NativeSpecialAttackTicksPerFrame);
        monster.RestoreNativeMeleeCursor(cursor with {
            FrameIndex = cursor.FrameIndex - (advance ? 1 : 0), TickCounter = advance ? 0 : counter,
        });
    }

    /** Native GroupUnity runs only after a mode completes, before AI repeats. */
    private void ApplyNativeCatacombsGroupUnityAfterModeCompletion(AuthoritativeCombatTarget target)
    {
        if (target.NativeInitialization is not { IsDungeonMonster: true }) return;
        AuthoritativeMonsterGroupUnity.Apply(target, world.CombatTargets, world.HasAiLineOfSight);
        world.ApplyNativeCatacombsGargoyleLeaderWakeAfterGroupUnity(target);
    }
}
