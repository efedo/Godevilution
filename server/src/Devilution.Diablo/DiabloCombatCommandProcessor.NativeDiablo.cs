namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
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

    // diablo.cpp GameLogic: DiabloDeath stops ProcessPlayers; monsters and missiles still update until PrepDoEnding.
    internal IReadOnlyList<DiabloDirectedGameplayEvent> AdvanceNativeDiabloEnding(ulong tick,
        IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (world.NativeDiabloEndingTick == 0) return [];
        if (tick >= world.NativeDiabloEndingTick) {
            world.AdvanceNativeDiabloDeath(tick, players, gameMode, difficulty);
            return [];
        }
        using var audio = world.NativeAudio?.Begin(tick, players);
        activePlayers = players;
        presentationTick = tick;
        var events = new List<DiabloDirectedGameplayEvent>();
        AdvanceMonstersWithPresentation(tick, players, events);
        AdvanceMissilesAndNativePortals(tick, players, events);
        ProcessManaShield(players);
        world.ProcessNativeVision(players);
        return events;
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
