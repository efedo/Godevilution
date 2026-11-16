namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** ProcessMonsters updates position.last before mode dispatch, including attacks, fades and walks. */
    private void UpdateNativeCounselorLastSeen(AuthoritativeCombatTarget target, IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (target.NativeAi != "Counselor" || !IsNativeCatacombsActor(target)
            || !IsMonsterVisibleToAnyPlayer(target, players) || SelectNativeEnemy(target, players) is not { } enemy) return;
        target.RestoreNativeAiVars(NativeCounselorVars(target) with {
            LastSeenEnemy = new(enemy.FuturePositionX, enemy.FuturePositionY),
        });
    }

    private static AuthoritativeNativeAiVars NativeCounselorVars(AuthoritativeCombatTarget target)
    {
        var initial = target.NativeInitialization!.InitialState;
        var vars = target.NativeAiVars ?? new(initial.Var1, initial.Var2, false, initial.Goal, initial.GoalVar1, initial.GoalVar2);
        return vars.LastSeenEnemy is not null ? vars : vars with { LastSeenEnemy = new(initial.Last.X, initial.Last.Y) };
    }

    /** legacy-native/game/monsters/monsters.cpp CounselorAi, including the otherwise invisible Move/Retreat walks. */
    private void NativeCounselorAi(NativeRangedAiContext context)
    {
        var monster = context.Target;
        if (monster.ActiveForTicks == 0) return;
        var md = context.LastDirection;
        if (monster.ActiveForTicks < NativeFullActiveWindow) NativeMonstCheckDoors(context);
        var v = random.GenerateRnd(100);
        var distance = context.Distance;
        if (context.Vars.Goal == NativeRetreatGoal) {
            var count = context.Vars.GoalVar1;
            context.Vars = context.Vars with { GoalVar1 = Math.Min(short.MaxValue, count + 1) };
            if (count <= 3) NativeRandomWalk(context, Opposite(md));
            else {
                context.Vars = context.Vars with { Goal = NativeNormalGoal };
                StartNativeCounselorFade(context, md, AuthoritativeNativeFade.In);
            }
        } else if (context.Vars.Goal == NativeMoveGoal) {
            if (distance >= 2 && monster.ActiveForTicks == NativeFullActiveWindow && context.SameTransparencyRegion) {
                var count = context.Vars.GoalVar1;
                context.Vars = context.Vars with { GoalVar1 = Math.Min(short.MaxValue, count + 1) };
                if (count < 2 * distance || !NativeIsDirOk(context, md)) NativeRoundWalk(context, md);
                else {
                    context.Vars = context.Vars with { Goal = NativeNormalGoal };
                    StartNativeCounselorFade(context, md, AuthoritativeNativeFade.In);
                }
            } else {
                context.Vars = context.Vars with { Goal = NativeNormalGoal };
                StartNativeCounselorFade(context, md, AuthoritativeNativeFade.In);
            }
        } else if (context.Vars.Goal == NativeNormalGoal) {
            if (distance >= 2) {
                if (v < 5 * (monster.Intelligence + 10) && NativeLineClearMovingMissile(context)) {
                    var missile = monster.Intelligence switch {
                        0 => "Firebolt", 1 => "ChargedBolt", 2 => "LightningControl", 3 => "Fireball",
                        _ => throw new InvalidDataException("Counselor intelligence must select one of four native missiles."),
                    };
                    var range = GetEffectiveMonsterDamageRange(monster, special: false);
                    StartNativeRangedAttack(context, missile, random.RandomIntBetween(range.Minimum, range.Maximum), special: false);
                } else if (random.GenerateRnd(100) < 30) {
                    context.Vars = context.Vars with { Goal = NativeMoveGoal, GoalVar1 = 0 };
                    StartNativeCounselorFade(context, md, AuthoritativeNativeFade.Out);
                } else NativeAiDelay(context, random.GenerateRnd(10) + 2 * (5 - monster.Intelligence));
            } else {
                monster.RestoreDirection(md);
                if (monster.HitPointsQ6 < monster.MaxHitPointsQ6 / 2) {
                    context.Vars = context.Vars with { Goal = NativeRetreatGoal, GoalVar1 = 0 };
                    StartNativeCounselorFade(context, md, AuthoritativeNativeFade.Out);
                } else if (context.Vars.Var1 == NativeDelayMode || random.GenerateRnd(100) < 2 * monster.Intelligence + 20) {
                    StartNativeRangedAttack(context, "Null", 0, special: false);
                    CreateNativeCounselorFlash(monster);
                } else NativeAiDelay(context, random.GenerateRnd(10) + 2 * (5 - monster.Intelligence));
            }
        }
        if (IsNativeStanding(context)) NativeAiDelay(context, random.GenerateRnd(10) + 5);
    }

    /** StartFadein/out: NewMonsterAnim; the shared mode loop supplies this update's single animation advance. */
    private static void StartNativeCounselorFade(NativeRangedAiContext context, int direction, AuthoritativeNativeFade fade)
    {
        context.Target.RestoreDirection(direction);
        if (fade == AuthoritativeNativeFade.In) context.Target.SetSneakHidden(false);
        BeginNativeFade(context.Target, fade, advanceImmediately: false);
    }
}
