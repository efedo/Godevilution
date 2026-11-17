using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** missiles.cpp AddFirebolt/AddChargedBolt/AddLightningControl/AddFireball, TARGET_PLAYERS monster branch. */
    private void CreateNativeHellMonsterMissile(AuthoritativeCombatTarget source, AuthoritativePlayerState enemy, string missile, int damage)
    {
        if (!TryGetMonsterMissile(source, out var mapping))
            throw new InvalidDataException("A native Counselor has no monster missile binding.");
        var kind = Enum.Parse<AuthoritativeNativeMonsterMissileKind>(missile);
        var speed = kind switch {
            AuthoritativeNativeMonsterMissileKind.Firebolt => 26,
            AuthoritativeNativeMonsterMissileKind.ChargedBolt => 8,
            AuthoritativeNativeMonsterMissileKind.LightningControl => 32,
            AuthoritativeNativeMonsterMissileKind.Fireball => 16,
            _ => throw new InvalidDataException("A Counselor selected a non-native missile."),
        };
        var x = enemy.FuturePositionX; var y = enemy.FuturePositionY;
        if (kind != AuthoritativeNativeMonsterMissileKind.LightningControl && (x, y) == (source.PositionX, source.PositionY)) {
            x += DirectionDisplacements[source.Direction].X; y += DirectionDisplacements[source.Direction].Y;
        }
        int? initialFrame = null;
        var path = 0;
        if (kind == AuthoritativeNativeMonsterMissileKind.ChargedBolt) {
            path = random.GenerateRnd(15) + 1;
            damage = 15;
            initialFrame = random.RandomIntBetween(1, 8) - 1;
        } else if (kind == AuthoritativeNativeMonsterMissileKind.LightningControl) {
            initialFrame = random.RandomIntBetween(1, 8) - 1;
        } else if (kind == AuthoritativeNativeMonsterMissileKind.Firebolt && damage == 0) {
            var range = GetEffectiveMonsterDamageRange(source, special: false);
            damage = random.RandomIntBetween(range.Minimum, range.Maximum);
        }
        var velocity = CalculateVelocity(source.PositionX, source.PositionY, x, y, speed);
        var p = new AuthoritativeProjectile(AllocateProjectileEntityId(), source.EntityId, enemy.EntityId, mapping.SpellId,
            source.LevelId, source.PositionX, source.PositionY, x, y, damage,
            kind is AuthoritativeNativeMonsterMissileKind.ChargedBolt or AuthoritativeNativeMonsterMissileKind.LightningControl
                ? AuthoritativeDamageType.Lightning : AuthoritativeDamageType.Fire, 0, 256) {
            Behavior = kind switch {
                AuthoritativeNativeMonsterMissileKind.Firebolt => AuthoritativeProjectileBehavior.Firebolt,
                AuthoritativeNativeMonsterMissileKind.ChargedBolt => AuthoritativeProjectileBehavior.MonsterChargedBolt,
                AuthoritativeNativeMonsterMissileKind.LightningControl => AuthoritativeProjectileBehavior.Lightning,
                _ => AuthoritativeProjectileBehavior.Fireball,
            },
            NativeMissileId = missile, Speed = speed, ImpactLifetime = 0,
            NativePresentationInitialFrame = initialFrame, OriginalDirection = source.Direction, PathIndex = path,
            VelocityX = velocity.X, VelocityY = velocity.Y,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(kind, source),
        };
        world.Projectiles.Add(p.EntityId, p);
    }

    /** CounselorAi -> AddFlashBottom/AddFlashTop: Bottom replaces damage with twice the monster level, Top retains 4. */
    private void CreateNativeCounselorFlash(AuthoritativeCombatTarget source)
    {
        if (!TryGetMonsterMissile(source, out var mapping))
            throw new InvalidDataException("A native Counselor has no monster missile binding.");
        foreach (var kind in new[] { AuthoritativeNativeMonsterMissileKind.FlashBottom, AuthoritativeNativeMonsterMissileKind.FlashTop }) {
            var p = new AuthoritativeProjectile(AllocateProjectileEntityId(), source.EntityId, 0, mapping.SpellId, source.LevelId,
                source.PositionX, source.PositionY, 0, 0,
                kind == AuthoritativeNativeMonsterMissileKind.FlashBottom ? 2 * GetEffectiveMonsterLevel(source) : 4,
                AuthoritativeDamageType.Magic, 0, 19) {
                Behavior = kind == AuthoritativeNativeMonsterMissileKind.FlashBottom
                    ? AuthoritativeProjectileBehavior.FlashBottom : AuthoritativeProjectileBehavior.FlashTop,
                NativeMissileId = kind.ToString(), ImpactLifetime = 0, OriginalDirection = source.Direction,
                NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(kind, source),
            };
            world.Projectiles.Add(p.EntityId, p);
        }
    }

    /** missiles.cpp ProcessFlashBottom/ProcessFlashTop, native tile order and shifted damage, including the source tile. */
    private void AdvanceNativeCounselorFlash(ulong tick, AuthoritativeProjectile p,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var duration = (int)p.RemainingTicks - 1;
        ReadOnlySpan<int> offsets = p.NativeMonsterMissile!.Kind == AuthoritativeNativeMonsterMissileKind.FlashBottom
            ? [3, -1, 7, 2, 1, 0] : [4, 5, 6];
        foreach (var offset in offsets) {
            var delta = offset == -1 ? (X: 0, Y: 0) : DirectionDisplacements[offset];
            CheckNativeMonsterMissileCollision(tick, p, p.PositionX + delta.X, p.PositionY + delta.Y,
                p.Damage, p.Damage, shifted: true, dontDeleteOnCollision: true, ref duration, players, events);
        }
        if (duration == 0) world.Projectiles.Remove(p.EntityId);
        else p.RemainingTicks = (uint)duration;
    }

    /** missiles.cpp ProcessChargedBolt: the 16-entry BPath, var3 countdown, actor-hit animation, and wall deletion. */
    private void AdvanceNativeCounselorChargedBolt(ulong tick, AuthoritativeProjectile p,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var duration = (int)p.RemainingTicks - 1;
        if (p.Phase != AuthoritativeProjectilePhase.Impact) {
            if (p.PathTicks == 0) {
                ReadOnlySpan<int> path = [-1, 0, 1, -1, 0, 1, -1, -1, 0, 0, 1, 1, 0, 1, -1, 0];
                var direction = p.OriginalDirection;
                if (path[p.PathIndex] == -1) direction = NativeLeft(direction);
                else if (path[p.PathIndex] == 1) direction = NativeRight(direction);
                p.PathIndex = (p.PathIndex + 1) & 15;
                var d = DirectionDisplacements[direction];
                var v = CalculateVelocity(p.PositionX, p.PositionY, p.PositionX + d.X, p.PositionY + d.Y, 8);
                p.VelocityX = v.X; p.VelocityY = v.Y; p.PathTicks = 16;
            } else p.PathTicks--;
            var hit = MoveNativeHellProjectile(tick, p, p.Damage, p.Damage, ignoreStart: false, ref duration, players, events);
            if (hit) {
                // Native ProcessChargedBolt clears position.offset, not position.traveled or the light offset.
                p.NativeSpriteOffset = new(0, 0);
                p.Phase = AuthoritativeProjectilePhase.Impact;
                p.VelocityX = p.VelocityY = 0; duration = 8;
            }
        }
        if (duration == 0 || !world.ContainsPosition(p.LevelId, p.PositionX, p.PositionY)) world.Projectiles.Remove(p.EntityId);
        else p.RemainingTicks = (uint)duration;
    }

    /** missiles.cpp ProcessFireball: source min/max on flight and nine CheckBlock-gated blast cells, then BigExplosion. */
    private void AdvanceNativeCounselorFireball(ulong tick, AuthoritativeProjectile p,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var duration = (int)p.RemainingTicks - 1;
        if (p.Phase != AuthoritativeProjectilePhase.Impact) {
            var range = NativeCounselorDamageRange(p.NativeMonsterMissile!);
            MoveNativeHellProjectile(tick, p, range.Minimum, range.Maximum, ignoreStart: true,
                ref duration, players, events);
            if (!world.ContainsPosition(p.LevelId, p.PositionX, p.PositionY)) {
                world.Projectiles.Remove(p.EntityId); return;
            }
            if (duration == 0) {
                ReadOnlySpan<int> offsets = [-1, 1, 5, 7, 6, 0, 3, 2, 4];
                foreach (var offset in offsets) {
                    var delta = offset == -1 ? (X: 0, Y: 0) : DirectionDisplacements[offset];
                    var x = p.PositionX + delta.X; var y = p.PositionY + delta.Y;
                    if (world.HasSolidLineOfSight(p.LevelId, p.StartX, p.StartY, x, y))
                        CheckNativeMonsterMissileCollision(tick, p, x, y, range.Minimum, range.Maximum,
                            shifted: false, dontDeleteOnCollision: true, ref duration, players, events);
                }
                PositionNativeFireballExplosion(p, players);
                p.Phase = AuthoritativeProjectilePhase.Impact;
                p.VelocityX = p.VelocityY = 0; duration = 14;
            }
        }
        // Native PutMissile deletes an explosion shifted beyond the dungeon edge.
        if (duration == 0 || !world.ContainsPosition(p.LevelId, p.PositionX, p.PositionY)) world.Projectiles.Remove(p.EntityId);
        else p.RemainingTicks = (uint)duration;
    }

    /** Native InitMonster scales min/max before ProcessFireball/LightningControl reads them; saves retain the base facts. */
    private (int Minimum, int Maximum) NativeCounselorDamageRange(AuthoritativeNativeMonsterMissileState source)
        => (rules.DifficultyRules.ApplyDamageScaling(source.SourceMinimumDamage, difficulty),
            rules.DifficultyRules.ApplyDamageScaling(source.SourceMaximumDamage, difficulty));

    /** missiles.cpp MoveMissileAndCheckMissileCol: native monster collision path; these callers retain the hit tile. */
    private bool MoveNativeHellProjectile(ulong tick, AuthoritativeProjectile p, int minimum, int maximum, bool ignoreStart,
        ref int duration, IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var visited = MoveNativeProjectile(p);
        var hit = false;
        foreach (var tile in visited) {
            if (!world.ContainsPosition(p.LevelId, tile.X, tile.Y)) {
                p.PositionX = tile.X; p.PositionY = tile.Y; return false;
            }
            if (ignoreStart && tile.X == p.StartX && tile.Y == p.StartY) continue;
            hit = CheckNativeMonsterMissileCollision(tick, p, tile.X, tile.Y, minimum, maximum,
                shifted: false, dontDeleteOnCollision: false, ref duration, players, events);
            if (duration != 0 || !hit && !world.IsMissileBlocked(p.LevelId, tile.X, tile.Y)) continue;
            p.TraveledX = tile.TraveledX; p.TraveledY = tile.TraveledY;
            p.PositionX = tile.X; p.PositionY = tile.Y; break;
        }
        if (!world.ContainsPosition(p.LevelId, p.PositionX, p.PositionY)) return false;
        var occupants = world.NativeActorOccupants(p.LevelId, p.PositionX, p.PositionY, players);
        if (visited.Count == 0 && p.NativeMonsterMissile!.LastCollisionTargetHash != occupants.Hash)
            hit = CheckNativeMonsterMissileCollision(tick, p, p.PositionX, p.PositionY, minimum, maximum,
                shifted: false, dontDeleteOnCollision: false, ref duration, players, events);
        p.NativeMonsterMissile = p.NativeMonsterMissile! with { LastCollisionTargetHash = occupants.Hash };
        return hit;
    }
}
