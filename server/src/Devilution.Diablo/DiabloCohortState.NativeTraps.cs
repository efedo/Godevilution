using Devilution.Domain;

namespace Devilution.Diablo;

public sealed partial record DiabloCohortState
{
    private void ValidateNativeTrapShape()
    {
        if (FormatVersion is not (NativeTrapFormatVersion or NativeProgressionFormatVersion or NativeDepthProgressionFormatVersion)) {
            if (NativeTraps is not null || Projectiles.Any(value => value?.NativeTrapArrow is not null))
                throw new InvalidDataException("Native trap state cannot be down-converted to an older cohort.");
            return;
        }
        if (NativeTraps is null || NativeTraps.Any(value => value is null))
            throw new InvalidDataException("Native trap cohorts require complete lifecycle records.");
        foreach (var state in NativeTraps) {
            if (state.Facts is null)
                throw new InvalidDataException("Native trap state is missing its immutable facts.");
            state.ValidateShape();
            if (state.FiredTick is ulong firedTick && firedTick > Tick)
                throw new InvalidDataException("A native trap firing tick is ahead of its checkpoint.");
        }
        if (FormatVersion is not (NativeProgressionFormatVersion or NativeDepthProgressionFormatVersion)
            && CathedralItems?.Levels.Count != 1)
            throw new InvalidDataException("Native traps require exactly one retained native level.");
        if (!NativeTraps.SequenceEqual(NativeTraps.OrderBy(value => FormatVersion is NativeProgressionFormatVersion or NativeDepthProgressionFormatVersion ? value.Facts.LevelId : 0U).ThenBy(value => value.Facts.TrapObjectSlot))
            || NativeTraps.Select(value => (FormatVersion is NativeProgressionFormatVersion or NativeDepthProgressionFormatVersion ? value.Facts.LevelId : 0U, value.Facts.TrapObjectSlot)).Distinct().Count() != NativeTraps.Count
            || NativeTraps.Select(value => value.Facts.TrapEntityId).Distinct().Count() != NativeTraps.Count
            || Objects.Select(value => value.EntityId).Distinct().Count() != Objects.Count)
            throw new InvalidDataException("Native trap identities must be unique and sorted by raw slot.");
        var objects = Objects.ToDictionary(value => value.EntityId);
        foreach (var state in NativeTraps) {
            state.ValidateShape();
            var facts = state.Facts;
            if (CathedralItems is null || !CathedralItems.Levels.Any(level => level.LevelId == facts.LevelId)
                || !objects.TryGetValue(facts.TrapEntityId, out var trap)
                || trap.NativeObjectId != facts.TrapNativeTypeId || trap.LevelId != facts.LevelId
                || trap.PositionX != facts.SourceX || trap.PositionY != facts.SourceY
                || !objects.TryGetValue(facts.TriggerEntityId, out var trigger)
                || trigger.NativeObjectId != facts.TriggerNativeTypeId || trigger.LevelId != facts.LevelId
                || trigger.PositionX != facts.TriggerX || trigger.PositionY != facts.TriggerY
                || trigger.TrapArmed != state.TriggerTrapArmed
                || facts.TriggerNativeTypeId == 48 && state.Disposition == DiabloNativeTrapDisposition.Fired && !trigger.Activated)
                throw new InvalidDataException("Native trap state conflicts with its retained source or trigger.");
        }
        var arrows = Projectiles.Where(value => value.NativeTrapArrow is not null).ToArray();
        foreach (var group in arrows.Where(value => value.NativeTrapArrow!.Stage != NativeObjectMissileStage.LightningSegment)
            .GroupBy(value => value.SourceEntityId)) {
            if (group.Count() == 1) continue;
            // Native ProcessNovaCommon emits 36 rays: one per square-perimeter aim, two per cardinal.
            if (group.Count() > 36 || group.Any(p => p.NativeTrapArrow is not { IntrinsicChest: true, MissileTypeId: 4 })
                || group.GroupBy(p => (X: p.TargetX - p.StartX, Y: p.TargetY - p.StartY))
                    .Any(aim => aim.Count() > (aim.Key.X == 0 || aim.Key.Y == 0 ? 2 : 1)))
                throw new InvalidDataException("A native one-shot trap cannot own duplicate live arrows or an invalid Nova fanout.");
        }
        foreach (var projectile in arrows) {
            var arrow = projectile.NativeTrapArrow!;
            arrow.ValidateShape(projectile);
            if (arrow.MissileTypeId is 4 or 42 && !NativeDungeonFamilies.SupportsNovaChestTraps(projectile.LevelId))
                throw new InvalidDataException("An intrinsic Nova belongs only to a Caves or Hell chest.");
            if (arrow.IntrinsicChest) {
                if (!objects.TryGetValue(projectile.SourceEntityId, out var chest)
                    || chest.NativeObjectId is < 68 or > 70 || !chest.Activated || chest.TrapArmed
                    || projectile.LevelId != chest.LevelId || projectile.TargetEntityId != chest.EntityId
                    || projectile.StartX != chest.PositionX || projectile.StartY != chest.PositionY)
                    throw new InvalidDataException("An intrinsic trap missile has no retained opened chest.");
                continue;
            }
            var owner = NativeTraps.SingleOrDefault(value => value.Facts.TrapObjectSlot == arrow.NativeObjectSlot
                && value.Facts.TrapEntityId == projectile.SourceEntityId);
            if (owner is null || owner.Disposition != DiabloNativeTrapDisposition.Fired
                || arrow.MissileTypeId != owner.Facts.MissileTypeId
                || projectile.LevelId != owner.Facts.LevelId
                || projectile.TargetEntityId != owner.Facts.TriggerEntityId
                || projectile.StartX != owner.Facts.SourceX || projectile.StartY != owner.Facts.SourceY
                || Math.Abs((long)projectile.TargetX - owner.Facts.TriggerX) > 1
                || Math.Abs((long)projectile.TargetY - owner.Facts.TriggerY) > 1)
                throw new InvalidDataException("A native trap arrow changed its fired owner, source or frozen aim.");
        }
    }
}
