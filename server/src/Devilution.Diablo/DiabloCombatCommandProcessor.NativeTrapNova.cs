using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** Native missiles.cpp AddNova, source-less chest trap: exactly three damage draws. */
    private static AuthoritativeProjectile AddTrapNova(uint entityId, uint source, uint trigger, uint levelId,
        int slot, int x, int y, int targetX, int targetY, int direction, DeterministicLegacyRandom random, int depth)
        => new(entityId, source, trigger, 0, levelId, x, y, targetX, targetY,
            depth / 2 + random.GenerateRnd(3) + random.GenerateRnd(3) + random.GenerateRnd(3),
            AuthoritativeDamageType.Lightning, 0, 1, allowZeroSpellId: true) {
            Behavior = AuthoritativeProjectileBehavior.NovaController, NativeMissileId = "Nova",
            OriginalDirection = direction, Speed = 0,
            NativeTrapArrow = new(slot, 0, 0) { IntrinsicChest = true, MissileTypeId = 42 },
        };

    /** Native ProcessNovaCommon: preserve duplicate cardinal rays, offset order, and each AddNovaBall frame draw. */
    internal void ProcessTrapNova(AuthoritativeProjectile controller)
    {
        ReadOnlySpan<(int X, int Y)> quarter = [(4, 0), (4, 1), (4, 2), (4, 3), (4, 4), (3, 4), (2, 4), (1, 4), (0, 4)];
        foreach (var q in quarter) {
            Add(q.X, q.Y); Add(-q.X, -q.Y); Add(-q.X, q.Y); Add(q.X, -q.Y);
        }
        world.Projectiles.Remove(controller.EntityId);
        void Add(int dx, int dy)
        {
            var x = controller.PositionX; var y = controller.PositionY;
            var velocity = CalculateVelocity(x, y, x + dx, y + dy, 16);
            var frame = random.RandomIntBetween(1, 8) - 1;
            var ball = new AuthoritativeProjectile(AllocateProjectileEntityId(), controller.SourceEntityId,
                controller.TargetEntityId, 0, controller.LevelId, x, y, x + dx, y + dy, controller.Damage,
                AuthoritativeDamageType.Lightning, 0, 255, allowZeroSpellId: true) {
                Behavior = AuthoritativeProjectileBehavior.NovaBall, NativeMissileId = "NovaBall",
                Speed = 16, VelocityX = velocity.X, VelocityY = velocity.Y, OriginalDirection = 0,
                NativePresentationInitialFrame = frame,
                NativeTrapArrow = controller.NativeTrapArrow! with { MissileTypeId = 4 },
            };
            AddNativeMissileFromMissile(ball);
        }
    }

    /** Native ProcessNovaBall: collision may stop on geometry, but an actor hit preserves this tick's duration. */
    internal void ProcessTrapNovaBall(ulong tick, AuthoritativeProjectile ball,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        var duration = checked((int)ball.RemainingTicks - 1);
        ball.NativeTrapArrow = ball.NativeTrapArrow! with { MissileDistance = ball.NativeTrapArrow.MissileDistance + 1 };
        MoveMissileAndCheckMissileCol(tick, ball, ball.Damage, ball.Damage, AuthoritativeDamageType.Lightning,
            false, ref duration, players, events, restoreOnActorHit: true);
        if (duration == 0 || !world.ContainsPosition(ball.LevelId, ball.PositionX, ball.PositionY))
            world.Projectiles.Remove(ball.EntityId);
        else ball.RemainingTicks = (uint)duration;
    }
}

public sealed partial record AuthoritativeNativeTrapArrowState
{
    private void ValidateNova(DiabloProjectileState p)
    {
        if (!IntrinsicChest || NativeObjectSlot is < 0 or >= 127 || Stage != NativeObjectMissileStage.Flight
            || p.DamageType != AuthoritativeDamageType.Lightning || p.Damage is < 0 or > 14
            || p.SpellId != 0 || p.AreaRadius != 0 || p.Phase != AuthoritativeProjectilePhase.Travel
            || p.OriginalDirection is < 0 or > 7 || LastCollisionTargetHash is < -256 or > 255
            || (uint)p.StartX >= 112 || (uint)p.StartY >= 112 || (uint)p.PositionX >= 112 || (uint)p.PositionY >= 112
            || (uint)p.TargetX >= 112 || (uint)p.TargetY >= 112)
            throw new InvalidDataException("A chest Nova changed its native payload or owner.");
        if (MissileTypeId == 42) {
            if (p.Behavior != AuthoritativeProjectileBehavior.NovaController || p.NativeMissileId != "Nova"
                || p.RemainingTicks != 1 || MissileDistance != 0 || LastCollisionTargetHash != 0
                || p.VelocityX != 0 || p.VelocityY != 0 || p.TraveledX != 0 || p.TraveledY != 0
                || p.Speed != 0 || p.PositionX != p.StartX || p.PositionY != p.StartY)
                throw new InvalidDataException("A chest Nova controller changed its one-tick state.");
            return;
        }
        var velocity = DiabloCombatCommandProcessor.NativeObjectMissileVelocity(p.StartX, p.StartY, p.TargetX, p.TargetY, 16);
        var tile = DiabloCombatCommandProcessor.NativeTrapArrowTile(p.StartX, p.StartY, p.TraveledX, p.TraveledY);
        if (Math.Max(Math.Abs(p.TargetX - p.StartX), Math.Abs(p.TargetY - p.StartY)) != 4
            || p.Behavior != AuthoritativeProjectileBehavior.NovaBall || p.NativeMissileId != "NovaBall" || p.Speed != 16
            || p.VelocityX != velocity.X || p.VelocityY != velocity.Y || p.RemainingTicks == 0
            || p.RemainingTicks + MissileDistance != 255 || p.OriginalDirection != 0
            || p.TraveledX != unchecked(velocity.X * (int)MissileDistance)
            || p.TraveledY != unchecked(velocity.Y * (int)MissileDistance)
            || p.PositionX != tile.X || p.PositionY != tile.Y)
            throw new InvalidDataException("A chest Nova ball changed its native flight trajectory.");
    }
}
