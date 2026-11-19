using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** missiles.cpp AddLightningControl, AddInfernoControl, AddGenericMagicMissile (TARGET_PLAYERS). */
    private void CreateNativeCavesMonsterMissile(AuthoritativeCombatTarget monster, AuthoritativePlayerState enemy,
        string missile, int damage)
    {
        if (!TryGetMonsterMissile(monster, out var mapping) || mapping.MissileId != missile)
            throw new InvalidDataException("A native Caves actor lost its missile mapping.");
        var kind = Enum.Parse<AuthoritativeNativeMonsterMissileKind>(missile);
        var state = AuthoritativeNativeMonsterMissileState.Create(kind, monster);
        var speed = kind == AuthoritativeNativeMonsterMissileKind.BloodStar ? 16 : 32;
        var x = enemy.FuturePositionX; var y = enemy.FuturePositionY;
        if (x == monster.PositionX && y == monster.PositionY && kind != AuthoritativeNativeMonsterMissileKind.ThinLightningControl) {
            x += DirectionDisplacements[monster.Direction].X; y += DirectionDisplacements[monster.Direction].Y;
        }
        var velocity = CalculateVelocity(monster.PositionX, monster.PositionY, x, y, speed);
        int? initialFrame = kind == AuthoritativeNativeMonsterMissileKind.ThinLightningControl
            ? random.RandomIntBetween(1, 8) - 1 : null;
        if (kind == AuthoritativeNativeMonsterMissileKind.BloodStar && damage == 0) {
            var range = GetEffectiveMonsterDamageRange(monster, special: false);
            damage = random.RandomIntBetween(range.Minimum, range.Maximum);
        }
        var projectile = new AuthoritativeProjectile(AllocateProjectileEntityId(), monster.EntityId, enemy.EntityId,
            mapping.SpellId, monster.LevelId, monster.PositionX, monster.PositionY, x, y, damage,
            mapping.DamageType!.Value, 0, 256) {
            Behavior = mapping.ProjectileBehavior, NativeMissileId = state.MissileId,
            NativePresentationInitialFrame = initialFrame, Speed = speed, ImpactLifetime = 0,
            VelocityX = velocity.X, VelocityY = velocity.Y, OriginalDirection = monster.Direction,
            NativeMonsterMissile = state,
        };
        world.AddGameplayProjectile(projectile.EntityId, projectile);
    }

    /** missiles.cpp ProcessLightningControl/SpawnLightning, ProcessInfernoControl. */
    private void AdvanceNativeCavesMissileController(AuthoritativeProjectile controller)
    {
        var state = controller.NativeMonsterMissile!;
        var lightning = state.Kind is AuthoritativeNativeMonsterMissileKind.ThinLightningControl or AuthoritativeNativeMonsterMissileKind.LightningControl;
        var duration = (int)controller.RemainingTicks - 1;
        var range = ResolveNativeMonsterMissileDamageRange(state, world.CombatTargets.GetValueOrDefault(controller.SourceEntityId));
        var damage = lightning ? 2 * random.RandomIntBetween(range.Minimum, range.Maximum) : 0;
        var previousX = controller.PositionX; var previousY = controller.PositionY;
        if (lightning) {
            duration--;
            foreach (var tile in MoveNativeProjectile(controller)) {
                if (world.IsMissileGeometryBlocked(controller.LevelId, tile.X, tile.Y)) {
                    controller.PositionX = tile.X; controller.PositionY = tile.Y;
                    duration = 0; break;
                }
            }
        } else {
            controller.TraveledX = unchecked(controller.TraveledX + controller.VelocityX);
            controller.TraveledY = unchecked(controller.TraveledY + controller.VelocityY);
            var tile = CalculateMissileTile(controller.StartX, controller.StartY, controller.TraveledX, controller.TraveledY);
            controller.PositionX = tile.X; controller.PositionY = tile.Y;
        }
        if (controller.PositionX != previousX || controller.PositionY != previousY) {
            if (world.ContainsPosition(controller.LevelId, controller.PositionX, controller.PositionY)
                && !world.IsMissileGeometryBlocked(controller.LevelId, controller.PositionX, controller.PositionY)) {
                CreateNativeCavesMissileSegment(controller, lightning, damage);
            } else duration = 0;
            if (!lightning) controller.PathIndex++;
        }
        if (duration <= 0 || !lightning && controller.PathIndex == 3)
            world.Projectiles.Remove(controller.EntityId);
        else controller.RemainingTicks = (uint)duration;
    }

    /** missiles.cpp AddLightning and AddInferno: parent offset/start, native duration, damage and random frame. */
    private void CreateNativeCavesMissileSegment(AuthoritativeProjectile parent, bool lightning, int damage)
    {
        var kind = parent.NativeMonsterMissile!.Kind == AuthoritativeNativeMonsterMissileKind.LightningControl
            ? AuthoritativeNativeMonsterMissileKind.CounselorLightning
            : lightning ? AuthoritativeNativeMonsterMissileKind.ThinLightning : AuthoritativeNativeMonsterMissileKind.Inferno;
        var state = parent.NativeMonsterMissile! with { Kind = kind, LastCollisionTargetHash = 0 };
        int? frame = lightning ? random.RandomIntBetween(1, 8) - 1 : null;
        if (!lightning) {
            var range = ResolveNativeMonsterMissileDamageRange(state, world.CombatTargets.GetValueOrDefault(parent.SourceEntityId));
            damage = random.RandomIntBetween(range.Minimum, range.Maximum);
        }
        var segment = new AuthoritativeProjectile(AllocateProjectileEntityId(), parent.SourceEntityId, 0,
            parent.SpellId, parent.LevelId, parent.PositionX, parent.PositionY, parent.StartX, parent.StartY,
            damage, parent.DamageType, 0, lightning ? (state.SourceNativeTypeId == 41 ? 8U : 10U) : (uint)(5 * parent.PathIndex + 20)) {
            Behavior = lightning ? AuthoritativeProjectileBehavior.LightningSegment : AuthoritativeProjectileBehavior.InfernoSegment,
            NativeMissileId = state.MissileId, NativePresentationInitialFrame = frame, NativeMonsterMissile = state,
            StartX = parent.StartX, StartY = parent.StartY, TraveledX = parent.TraveledX, TraveledY = parent.TraveledY,
            ImpactLifetime = 0,
        };
        AddNativeMissileFromMissile(segment);
    }

    /** missiles.cpp ProcessInferno: Q6 damage every update, including the initially invisible delay. */
    private void AdvanceNativeMonsterInferno(ulong tick, AuthoritativeProjectile projectile,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var duration = (int)projectile.RemainingTicks - 1;
        var remaining = duration;
        var hit = CheckNativeMonsterMissileCollision(tick, projectile, projectile.PositionX, projectile.PositionY,
            projectile.Damage, projectile.Damage, shifted: true, dontDeleteOnCollision: false, ref duration, players, events);
        if (duration == 0 && hit) duration = remaining;
        if (duration == 0) world.Projectiles.Remove(projectile.EntityId);
        else projectile.RemainingTicks = (uint)duration;
    }

    /** missiles.cpp AddRhino for a Snake: Attack graphic starts on native frame 7; speed 18. */
    private void CreateNativeSnakeCharge(NativeRangedAiContext context)
    {
        var monster = context.Target;
        if (!TryGetMonsterMissile(monster, out var mapping) || mapping.MissileId != "Rhino")
            throw new InvalidDataException("A native Snake lost its Rhino missile mapping.");
        AddNativeMonsterCharge(monster, context.Enemy, context.EnemyX, context.EnemyY, mapping.SpellId);
        world.PlayNativeMonsterSound(monster, "attack", random.GenerateRnd(2));
        context.Vars = context.Vars with { Charging = true };
    }

    private void AddNativeMonsterCharge(AuthoritativeCombatTarget monster, AuthoritativePlayerState enemy,
        int destinationX, int destinationY, uint spellId)
    {
        var velocity = CalculateVelocity(monster.PositionX, monster.PositionY, destinationX, destinationY, 18);
        var projectile = new AuthoritativeProjectile(AllocateProjectileEntityId(), monster.EntityId, enemy.EntityId,
            spellId, monster.LevelId, monster.PositionX, monster.PositionY, destinationX, destinationY,
            0, AuthoritativeDamageType.Physical, 0, 256) {
            Behavior = AuthoritativeProjectileBehavior.SnakeCharge, NativeMissileId = "Rhino",
            Speed = 18, ImpactLifetime = 0, VelocityX = velocity.X, VelocityY = velocity.Y,
            OriginalDirection = monster.Direction,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Rhino, monster),
        };
        world.AddGameplayProjectile(projectile.EntityId, projectile);
    }

    private bool NativeChargeTileAvailable(AuthoritativeCombatTarget monster, int x, int y,
        IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!world.IsWalkable(monster.LevelId, x, y) || world.IsOccupied(monster.LevelId, x, y, [], monster.EntityId)) return false;
        // IsTileAvailable reads dPlayer/dMonster: death cleared player markers, but a dying monster keeps its tile until corpse creation.
        for (var i = 0; i < players.Count; i++) {
            var player = players[i];
            if (player.LevelId == monster.LevelId && player.Life > 0
                && (player.PositionX == x && player.PositionY == y
                    || player.IsMoving && player.FuturePositionX == x && player.FuturePositionY == y)) return false;
        }
        foreach (var other in world.CombatTargets.Values)
            if (other.EntityId != monster.EntityId && other.LevelId == monster.LevelId
                && (other.DeathTicksRemaining > 0 || other.IsPetrified)
                && other.PositionX == x && other.PositionY == y) return false;
        return NativeChargeTileSafe(monster, x, y);
    }

    /** monsters.cpp IsTileSafe: only Fire Wall/Lightning Wall flags, and immunity rather than resistance. */
    private bool NativeChargeTileSafe(AuthoritativeCombatTarget monster, int x, int y)
    {
        var diablo = monster.NativeInitialization?.Binding.NativeTypeId == 110; // MT_DIABLO always fears both walls.
        foreach (var missile in world.Projectiles.Values) {
            if (missile.LevelId != monster.LevelId || missile.PositionX != x || missile.PositionY != y
                || missile.RemainingTicks == 0 || missile.Behavior != AuthoritativeProjectileBehavior.FireWallSegment) continue;
            if (missile.DamageType == AuthoritativeDamageType.Fire && (diablo || monster.FireResistance < 100)
                || missile.DamageType == AuthoritativeDamageType.Lightning && (diablo || monster.LightningResistance < 100)) return false;
        }
        return true;
    }

    /** missiles.cpp ProcessRhino and monsters.cpp MissToMonst. Only Snakes use the two-step probe. */
    private void AdvanceNativeMonsterCharge(ulong tick, AuthoritativeProjectile projectile,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        if (!world.CombatTargets.TryGetValue(projectile.SourceEntityId, out var monster)
            || monster.HitPointsQ6 <= 0 || monster.NativeAiVars is not { Charging: true }) {
            world.Projectiles.Remove(projectile.EntityId); return;
        }
        if (monster.IsPetrified) {
            monster.RestoreNativeAiVars(monster.NativeAiVars with { Charging = false });
            world.Projectiles.Remove(projectile.EntityId); return;
        }
        var previous = CalculateMissileTile(projectile.StartX, projectile.StartY, projectile.TraveledX, projectile.TraveledY);
        var snake = monster.NativeAi == "Snake";
        var lookahead = snake ? CalculateMissileTile(projectile.StartX, projectile.StartY,
            unchecked(projectile.TraveledX + 2 * projectile.VelocityX), unchecked(projectile.TraveledY + 2 * projectile.VelocityY)) : default;
        projectile.TraveledX = unchecked(projectile.TraveledX + projectile.VelocityX);
        projectile.TraveledY = unchecked(projectile.TraveledY + projectile.VelocityY);
        var next = CalculateMissileTile(projectile.StartX, projectile.StartY, projectile.TraveledX, projectile.TraveledY);
        projectile.PositionX = next.X; projectile.PositionY = next.Y;
        var native = monster.NativeInitialization!;
        var frame = 6 + projectile.PathTicks / Math.Max(1, native.NativeAttackTicksPerFrame);
        if (!NativeChargeTileAvailable(monster, next.X, next.Y, players)
            || snake && (!NativeChargeTileAvailable(monster, lookahead.X, lookahead.Y, players)
                || frame >= native.NativeAttackFrameCount - 1)) {
            monster.ApplyKnockback(previous.X, previous.Y);
            monster.RestoreDirection(projectile.OriginalDirection);
            monster.RestoreNativeAiVars(monster.NativeAiVars with { Charging = false });
            StartNativeStand(monster, NativeChargeMode);
            // Native MissToMonst starts hit recovery after resetting the charge.
            world.PlayNativeMonsterSound(monster, "hit", random.GenerateRnd(2));
            // Native's collision position is the one-step position, even when only the two-step lookahead was blocked.
            var victim = players.FirstOrDefault(player => player.LevelId == monster.LevelId && player.Life >= 64
                && player.PositionX == next.X && player.PositionY == next.Y);
            if (victim is not null) {
                var damageAllowed = !IsPlayerProtectedByFlash(victim) && !IsPlayerEtherealized(victim);
                if (damageAllowed)
                    ResolveMonsterMeleeEffect(monster, victim, players, tick, events, victim.ArmorClass,
                        unchecked((uint)tick ^ monster.EntityId ^ victim.EntityId), usesSpecialAttack: true, attackToHitOverride: 500,
                        nativeChargeDamage: true);
                // MissToMonst checks forced recovery and displacement after MonsterAttackPlayer,
                // even when Flash or Etherealize prevented the attack from dealing damage.
                if ((damageAllowed || UsesCurrentNativeSoundRules) && !snake && victim.CombatMode != DiabloPlayerCombatMode.Death) {
                    if (victim.CombatMode != DiabloPlayerCombatMode.GotHit) {
                        PlayNativePlayerHitSound(victim);
                        StartHit(victim, GetPlayerClass(victim), tick, playSound: false);
                    }
                    ApplyRhinoChargeKnockback(monster, victim, players,
                        UsesCurrentNativeSoundRules ? (projectile.StartX, projectile.StartY) : null);
                }
            }
            world.Projectiles.Remove(projectile.EntityId);
            return;
        }
        monster.ApplyKnockback(next.X, next.Y);
        // missiles.cpp MoveMissilePos adjusts only the draw tile; next update resets it from traveled.
        var drawDirection = projectile.OriginalDirection switch { 6 => 7, 2 => 1, 0 or 1 or 7 => 0, _ => -1 };
        if (drawDirection >= 0) {
            var dx = DirectionDisplacements[drawDirection].X; var dy = DirectionDisplacements[drawDirection].Y;
            if (NativeChargeTileAvailable(monster, next.X + dx, next.Y + dy, players)) {
                projectile.PositionX += dx; projectile.PositionY += dy;
            }
        }
        projectile.PathTicks++;
        projectile.NativeMonsterMissile = projectile.NativeMonsterMissile! with { MissileDistance = (uint)projectile.PathTicks };
    }
}
