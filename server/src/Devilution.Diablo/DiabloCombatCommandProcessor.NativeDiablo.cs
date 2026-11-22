using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private (AuthoritativePlayerState? Player, AuthoritativeCombatTarget? Golem) SelectNativeDiabloEnemy(
        AuthoritativeCombatTarget diablo, IReadOnlyList<AuthoritativePlayerState> players)
        => SelectNativeDiabloEnemy(diablo, players, world.CombatTargets.Values, world.FindLevelGeometry(diablo.LevelId), gameMode);

    // monsters.cpp UpdateEnemy: rank current cells by room then walking distance, and aim at the future cell.
    internal static (AuthoritativePlayerState? Player, AuthoritativeCombatTarget? Golem) SelectNativeDiabloEnemy(
        AuthoritativeCombatTarget diablo, IReadOnlyList<AuthoritativePlayerState> players,
        IEnumerable<AuthoritativeCombatTarget> monsters, AuthoritativeLevel? geometry, DiabloGameMode mode)
    {
        AuthoritativePlayerState? playerEnemy = null;
        AuthoritativeCombatTarget? golemEnemy = null;
        var sameRoom = false;
        var distance = long.MaxValue;

        foreach (var player in players.OrderBy(player => player.EntityId)) {
            if (player.LevelId != diablo.LevelId
                || player.CombatMode is DiabloPlayerCombatMode.NewLevel or DiabloPlayerCombatMode.Quit
                || mode == DiabloGameMode.Multiplayer && player.Life < DeterministicFixedPointQ6.Scale)
                continue;
            if (Prefer(player.PositionX, player.PositionY))
                playerEnemy = player;
        }
        // Native IsRanged excludes Diablo. Golem slots are reserved in player order, and
        // a Golem in the holding cell (1,0) does not participate in the fight.
        var golems = monsters.Where(monster => monster.IsPlayerMinion && monster.LevelId == diablo.LevelId
            && monster.HitPoints >= 1 && (monster.PositionX, monster.PositionY) != (1, 0)
            && DeterministicGridMetrics.ChebyshevDistance(diablo.PositionX, diablo.PositionY,
                monster.PositionX, monster.PositionY) < 2)
            .OrderBy(monster => monster.OwnerPlayerId).ThenBy(monster => monster.EntityId);
        foreach (var monster in golems) {
            if (Prefer(monster.PositionX, monster.PositionY)) {
                playerEnemy = null;
                golemEnemy = monster;
            }
        }
        return (playerEnemy, golemEnemy);

        bool Prefer(int x, int y)
        {
            var room = geometry?.IsSameTransparencyRegion(diablo.PositionX, diablo.PositionY, x, y) ?? true;
            var steps = DeterministicGridMetrics.ChebyshevDistance(diablo.PositionX, diablo.PositionY, x, y);
            if (sameRoom && !room || room == sameRoom && steps >= distance)
                return false;
            sameRoom = room;
            distance = steps;
            return true;
        }
    }

    // monsters.cpp MonsterAttackMonster: native hit roll, whole damage, then hit or death sound.
    private void ResolveDiabloGolemHit(AuthoritativeCombatTarget diablo, AuthoritativeCombatTarget golem, bool special)
    {
        if (golem.HitPoints < 1 || golem.DialogueMessageId != 0 || IsNativeRetreatTarget(golem)) return;
        var roll = random.GenerateRnd(100);
        if (!golem.IsPetrified && roll >= GetEffectiveMonsterToHit(diablo, special)) return;
        var damageQ6 = DeterministicFixedPointQ6.FromWhole(RollEffectiveMonsterDamage(diablo, special));
        golem.ApplyDamageQ6(damageQ6);
        if (golem.HitPointsQ6 == 0) {
            golem.CancelMovement();
            InterruptNativeMelee(golem);
            golem.RestoreDirection(0); // MonsterDeath uses South for MT_GOLEM.
            BeginNativeDeathPresentation(golem);
            golem.BeginDeathAnimation();
            random.Restore(golem.MonsterItemSeed);
            world.PlayNativeMonsterSound(golem, "death", random.GenerateRnd(2));
        } else {
            world.PlayNativeMonsterSound(golem, "hit", random.GenerateRnd(2));
            if (!golem.IsPetrified && IsNativeHardHit(golem, damageQ6)) {
                golem.RestoreDirection(Opposite(diablo.Direction));
                golem.CancelMovement();
                if (golem.NativeInitialization is { NativeHitRecoveryFrameCount: > 0 })
                    BeginNativeHitRecovery(golem);
            }
        }
    }

    // missiles.cpp AddDiabloApocalypse: add a physical Boom immediately at each player future tile with a clear missile line.
    private void AddNativeDiabloApocalypse(AuthoritativeCombatTarget diablo,
        IReadOnlyList<AuthoritativePlayerState> players, int damage)
    {
        if (!TryGetMonsterMissile(diablo, out var mapping) || mapping.MissileId != "DiabloApocalypse")
            throw new InvalidDataException("Native Diablo has no Apocalypse missile mapping.");
        foreach (var player in players) {
            if (player.LevelId != diablo.LevelId
                || !world.HasApocalypseLineOfSight(diablo.LevelId, diablo.PositionX, diablo.PositionY,
                    player.FuturePositionX, player.FuturePositionY))
                continue;
            var id = AllocateProjectileEntityId();
            world.AddGameplayProjectile(id, new(id, diablo.EntityId, player.EntityId, mapping.SpellId, diablo.LevelId,
                player.FuturePositionX, player.FuturePositionY, player.FuturePositionX, player.FuturePositionY,
                damage, AuthoritativeDamageType.Physical, 0, AuthoritativeDiabloQuads.BoomLifetime) {
                Behavior = AuthoritativeProjectileBehavior.ApocalypseBoom,
                NativeMissileId = "DiabloApocalypseBoom", ImpactLifetime = 0,
                NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.DiabloApocalypseBoom, diablo),
            });
        }
    }

    // missiles.cpp ProcessApocalypseBoom: collision stays at the placed tile until the first hit.
    private void AdvanceNativeDiabloApocalypseBoom(ulong tick, AuthoritativeProjectile boom,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var duration = checked((int)boom.RemainingTicks - 1);
        if (!boom.ApocalypseHit)
            boom.ApocalypseHit = CheckNativeMonsterMissileCollision(tick, boom, boom.PositionX, boom.PositionY,
                boom.Damage, boom.Damage, shifted: false, dontDeleteOnCollision: true, ref duration, players, events);
        if (duration == 0) world.Projectiles.Remove(boom.EntityId);
        else boom.RemainingTicks = (uint)duration;
    }

    // monsters.cpp DiabloDeath and MonsterDeath: mark the quest done, stop player input and start the death sequence.
    private void StartNativeDiabloDeath(AuthoritativeCombatTarget diablo, AuthoritativePlayerState killer,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloGameplayEvent> events)
    {
        world.VictoryTriggered = true;
        // A player attack before ProcessMonsters already spends the first death update on this tick.
        world.NativeDiabloEndingTick = checked(presentationTick + AuthoritativeDiabloQuads.DeathUpdates
            - (diablo.NativeDeathPresentation?.ProcessAnimationPending == true ? 1UL : 0UL));
        var quest = world.Quests[AuthoritativeDiabloQuads.Quest];
        quest.Active = false;
        quest.Completed = true;
        quest.Progress = quest.RequiredProgress;
        if (gameMode == DiabloGameMode.SinglePlayer)
            killer.DiabloKillLevel = Math.Max(killer.DiabloKillLevel, checked((uint)difficulty + 1));

        foreach (var player in players.Where(player => player.LevelId == diablo.LevelId)) {
            player.CurrentAction = null;
            player.NativeWalkPath = null;
            player.NativeQueuedRangedAttack = null;
            player.CombatModeEndTick = 0;
            player.CombatMode = player.Life <= 0 ? DiabloPlayerCombatMode.Death : DiabloPlayerCombatMode.Stand;
        }
        if (diablo.ActiveForTicks != 0) {
            // DiabloDeath starts the other monsters' deaths directly. These are not rewarded kills.
            foreach (var monster in world.CombatTargets.Values.Where(monster =>
                         monster.LevelId == diablo.LevelId && monster != diablo && monster.HitPointsQ6 > 0)) {
                monster.DefeatForDialogue();
                monster.IsPetrified = false;
                InterruptNativeMelee(monster);
                world.CancelNativeRangedAction(monster.EntityId);
                world.InterruptNativeInitialSpecialStand(monster.EntityId);
                world.InterruptNativeCatacombsGargoyle(monster.EntityId);
                BeginNativeDeathPresentation(monster);
            }
        }
        events.Add(new(DiabloGameplayEventKind.Victory, killer.EntityId, diablo.EntityId, checked((int)killer.DiabloKillLevel)));
    }
}
