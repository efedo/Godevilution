using Devilution.Domain;
namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    private readonly Dictionary<uint, AuthoritativeNativeRangedAction> nativeRangedActions = [];

    private AuthoritativeMonsterMissileCatalog? NativeRangedMissiles(uint levelId)
        => FindLevelState(levelId)?.RangedMissiles;

    internal IReadOnlyList<AuthoritativeNativeRangedAction> CaptureNativeRangedActions()
        => CaptureNativeRangedActionsCore(null);

    internal IReadOnlyList<AuthoritativeNativeRangedAction> CaptureNativeRangedActions(
        uint levelId)
        => CaptureNativeRangedActionsCore(levelId);

    private IReadOnlyList<AuthoritativeNativeRangedAction> CaptureNativeRangedActionsCore(
        uint? levelId)
    {
        var values = nativeRangedActions.Values
            .Where(action => levelId is null || action.LevelId == levelId)
            .OrderBy(action => action.LevelId)
            .ThenBy(action => action.NativeSlot)
            .ToArray();
        foreach (var action in values) {
            action.ValidateShape();
            if (!CombatTargets.TryGetValue(action.EntityId, out var target))
                throw new InvalidDataException("A pending Catacombs ranged action lost its live actor before capture.");
            var bindings = RequireNativeRangedBindings(target);
            action.ValidateTarget(target, bindings.Fingerprint);
            ValidateNativeRangedActor(target, bindings);
            action.ValidateMissile(ResolveNativeRangedMissile(bindings, target, action));
        }
        return Array.AsReadOnly(values.Select(action => action with { }).ToArray());
    }

    internal void ConfigureNativeRangedActions(
        AuthoritativeNativePopulationBindings bindings,
        AuthoritativeMonsterMissileCatalog missiles,
        IReadOnlyList<AuthoritativeNativeRangedAction>? saved = null)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(missiles);
        var actual = saved ?? Array.Empty<AuthoritativeNativeRangedAction>();
        if (!bindings.UsesExtendedMonsterState
            || !bindings.ItemFamilyContext.Descriptor.Contains(bindings.Depth)
            || bindings.LevelId == 0
            || NativePopulationForLevel(bindings.LevelId) is not { } current
            || !ReferenceEquals(current, bindings)
            || actual.Count > AuthoritativeCathedralThemeRoomState.MonsterCapacity
            || NativeRangedMissiles(bindings.LevelId) is not null)
            throw new InvalidDataException("Catacombs ranged actions require one exact, unconfigured floor owner.");

        ValidateNativeRangedMissileCoverage(bindings, missiles);

        var ids = new HashSet<uint>();
        var slots = new HashSet<int>();
        var detached = new List<AuthoritativeNativeRangedAction>(actual.Count);
        foreach (var action in actual) {
            ArgumentNullException.ThrowIfNull(action);
            action.ValidateShape();
            if (action.LevelId != bindings.LevelId
                || action.PopulationFingerprint != bindings.Fingerprint
                || action.MetadataFingerprint != bindings.MonsterMetadataFingerprint
                || !ids.Add(action.EntityId)
                || !slots.Add(action.NativeSlot)
                || nativeRangedActions.ContainsKey(action.EntityId)
                || !CombatTargets.TryGetValue(action.EntityId, out var target))
                throw new InvalidDataException("A saved Catacombs ranged action changed its floor owner or actor order.");
            if (!missiles.TryGet(target.NativeAi ?? string.Empty, target.MonsterId, out var missile)
                || missile.NativeAi != target.NativeAi
                || missile.MissileId != action.MissileId)
                throw new InvalidDataException("A saved Catacombs ranged action is detached from its configured missile row.");
            action.ValidateTarget(target, bindings.Fingerprint);
            ValidateNativeRangedActor(target, bindings);
            action.ValidateMissile(missile);
            detached.Add(action with { });
        }

        foreach (var action in detached)
            nativeRangedActions.Add(action.EntityId, action);
        LevelStateFor(bindings.LevelId).RangedMissiles = missiles;
    }

    /** Checks the complete owner/action relationship before admission, capture, or restore. */
    internal void ValidateNativeRangedActions(AuthoritativeNativePopulationBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        if (!bindings.UsesExtendedMonsterState
            || !bindings.ItemFamilyContext.Descriptor.Contains(bindings.Depth)
            || NativePopulationForLevel(bindings.LevelId) is not { } current
            || !ReferenceEquals(current, bindings)
            || NativeRangedMissiles(bindings.LevelId) is null)
            throw new InvalidDataException("Catacombs ranged action state is not configured for this exact floor owner.");

        if (LevelValues(state => state.RangedMissiles).Any(entry =>
                NativePopulationForLevel(entry.Key) is not { UsesExtendedMonsterState: true }))
            throw new InvalidDataException("Catacombs ranged configuration contains an orphan floor or missile catalog.");

        foreach (var action in nativeRangedActions.Values) {
            var actionBindings = NativePopulationForLevel(action.LevelId);
            if (actionBindings is not { UsesExtendedMonsterState: true }
                || !actionBindings.ItemFamilyContext.Descriptor.Contains(actionBindings.Depth)
                || actionBindings.LevelId != action.LevelId
                || NativeRangedMissiles(action.LevelId) is null
                || !CombatTargets.TryGetValue(action.EntityId, out var target))
                throw new InvalidDataException("A pending Catacombs ranged action is detached from its live floor owner or combat target.");
            action.ValidateTarget(target, actionBindings.Fingerprint);
            ValidateNativeRangedActor(target, actionBindings);
            action.ValidateMissile(ResolveNativeRangedMissile(actionBindings, target, action));
        }
    }

    internal bool HasNativeRangedAction(uint entityId)
        => nativeRangedActions.ContainsKey(entityId);

    internal bool TryGetNativeRangedAction(
        AuthoritativeCombatTarget target,
        out AuthoritativeNativeRangedAction action)
    {
        ArgumentNullException.ThrowIfNull(target);
        action = null!;
        if (!nativeRangedActions.TryGetValue(target.EntityId, out var current))
            return false;
        if (!CombatTargets.TryGetValue(target.EntityId, out var liveTarget) || !ReferenceEquals(target, liveTarget))
            throw new InvalidDataException("A Catacombs ranged action cannot advance a detached target clone.");
        var bindings = RequireNativeRangedBindings(target);
        current.ValidateTarget(target, bindings.Fingerprint);
        ValidateNativeRangedActor(target, bindings);
        current.ValidateMissile(ResolveNativeRangedMissile(bindings, target, current));
        action = current with { };
        return true;
    }

    internal void StartNativeRangedAction(
        AuthoritativeCombatTarget target,
        AuthoritativeMonsterMissileDefinition missile,
        AuthoritativePlayerState victim,
        uint attackSeed)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(missile);
        ArgumentNullException.ThrowIfNull(victim);
        var bindings = RequireNativeRangedBindings(target);
        if (NativeRangedMissiles(bindings.LevelId) is null
            || !CombatTargets.TryGetValue(target.EntityId, out var currentTarget)
            || !ReferenceEquals(target, currentTarget)
            || nativeRangedActions.ContainsKey(target.EntityId))
            throw new InvalidOperationException("A Catacombs ranged action requires an active, configured actor without another action.");
        ValidateNativeRangedActor(target, bindings);
        ValidateNativeRangedMissile(bindings, target, missile);
        if (victim.EntityId == 0 || victim.LevelId != target.LevelId)
            throw new InvalidDataException("A Catacombs ranged action requires a same-floor target.");

        var action = AuthoritativeNativeRangedAction.Create(
            target, missile, victim.EntityId, victim.FuturePositionX, victim.FuturePositionY,
            attackSeed, bindings.Fingerprint);
        action.ValidateMissile(missile);
        target.ClearNativePresentationCursor();
        nativeRangedActions.Add(target.EntityId, action);
    }

    internal AuthoritativeNativeRangedActionStep AdvanceNativeRangedAction(
        AuthoritativeCombatTarget target,
        AuthoritativeMonsterMissileDefinition missile,
        int? targetFutureX,
        int? targetFutureY)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(missile);
        if (targetFutureX.HasValue != targetFutureY.HasValue)
            throw new InvalidDataException("A Catacombs ranged target endpoint must provide both coordinates or neither.");
        if (!TryGetNativeRangedAction(target, out var action))
            throw new InvalidOperationException("No Catacombs ranged action is active for this actor.");
        var bindings = RequireNativeRangedBindings(target);
        ValidateNativeRangedMissile(bindings, target, missile);
        if (targetFutureX is { } x && targetFutureY is { } y)
            action = action with { TargetX = x, TargetY = y };
        action.ValidateShape();
        var step = action.Advance();
        if (step.Completed)
            nativeRangedActions.Remove(target.EntityId);
        else
            nativeRangedActions[target.EntityId] = step.Action;
        return step;
    }

    internal void CancelNativeRangedAction(uint entityId)
        => nativeRangedActions.Remove(entityId);

    /** Returns whether a C2 initial SpecialStand cursor still owns this tick and whether it ended naturally. */
    internal (bool Active, bool CompletedNaturally) AdvanceNativeCatacombsInitialSpecialStand(
        AuthoritativeCombatTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.NativeInitialization is not { IsDungeonMonster: true }
            || !nativeInitialSpecialStand.TryGetValue(target.EntityId, out var before)
            || before.Completed)
            return (false, false);
        if (target.IsPetrified && target.HitPointsQ6 > 0)
            return (true, false);

        var active = AdvanceNativeInitialSpecialStand(target);
        var completedNaturally = !active
            && nativeInitialSpecialStand.TryGetValue(target.EntityId, out var after)
            && after.Completed
            && target.HitPointsQ6 > 0
            && !target.IsMoving
            && target.NativeMeleeCursor is not { HitRecovery: true };
        return (active, completedNaturally);
    }

    /** Advances a generated Catacombs sarcophagus or barrel skeleton emergence. */
    internal (bool Active, bool CompletedNaturally) AdvanceNativeCatacombsObjectEmergence(
        AuthoritativeCombatTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var sarcophagus = nativeSarcophagiByEntityId.Values.FirstOrDefault(value =>
            value.LinkedMonsterEntityId == target.EntityId
            && value.ActorState == DiabloNativeSarcophagusActorState.Emerging);
        if (sarcophagus is not null) {
            var active = AdvanceNativeSarcophagusSpecialStand(target);
            var completed = !active
                && nativeSarcophagiByEntityId.TryGetValue(sarcophagus.EntityId, out var current)
                && current.ActorState == DiabloNativeSarcophagusActorState.Active
                && IsNativeCatacombsEmergenceCompletion(target);
            return (active, completed);
        }

        var barrel = nativeBarrelsByEntityId.Values.FirstOrDefault(value =>
            value.LinkedMonsterEntityId == target.EntityId
            && value.ActorState == DiabloNativeBarrelActorState.Emerging);
        if (barrel is not null) {
            var active = AdvanceNativeBarrelSpecialStand(target);
            var completed = !active
                && nativeBarrelsByEntityId.TryGetValue(barrel.EntityId, out var current)
                && current.ActorState == DiabloNativeBarrelActorState.Active
                && IsNativeCatacombsEmergenceCompletion(target);
            return (active, completed);
        }

        return (false, false);
    }

    private static bool IsNativeCatacombsEmergenceCompletion(AuthoritativeCombatTarget target)
        => target.HitPointsQ6 > 0
            && !target.IsPetrified
            && !target.IsMoving
            && target.NativeMeleeCursor is not { HitRecovery: true };

    private AuthoritativeNativePopulationBindings RequireNativeRangedBindings(
        AuthoritativeCombatTarget target)
    {
        var bindings = NativePopulationForEntity(target.EntityId);
        if (bindings is null
            || !bindings.UsesExtendedMonsterState
            || !bindings.ItemFamilyContext.Descriptor.Contains(bindings.Depth)
            || bindings.LevelId != target.LevelId
            || target.NativeInitialization is not { } initialization
            || initialization.DungeonDepth != bindings.Depth
            || initialization.MetadataFingerprint != bindings.MonsterMetadataFingerprint)
            throw new InvalidDataException("A Catacombs ranged action has no matching admitted floor binding.");
        return bindings;
    }

    private AuthoritativeMonsterMissileDefinition ResolveNativeRangedMissile(
        AuthoritativeNativePopulationBindings bindings,
        AuthoritativeCombatTarget target,
        AuthoritativeNativeRangedAction action)
    {
        if (NativeRangedMissiles(bindings.LevelId) is not { } catalog
            || !catalog.TryGet(target.NativeAi ?? string.Empty, target.MonsterId, out var missile)
            || missile.NativeAi != target.NativeAi
            || missile.MissileId != action.MissileId)
            throw new InvalidDataException("A Catacombs ranged action has no matching floor missile catalog row.");
        return missile;
    }

    private void ValidateNativeRangedMissile(
        AuthoritativeNativePopulationBindings bindings,
        AuthoritativeCombatTarget target,
        AuthoritativeMonsterMissileDefinition missile)
    {
        if (NativeRangedMissiles(bindings.LevelId) is not { } catalog
            || !catalog.TryGet(target.NativeAi ?? string.Empty, target.MonsterId, out var configured)
            || configured.NativeAi != target.NativeAi
            || AuthoritativeNativeRangedAction.ComputeMissileMappingFingerprint(configured)
                != AuthoritativeNativeRangedAction.ComputeMissileMappingFingerprint(missile))
            throw new InvalidDataException("A Catacombs ranged action changed its admitted missile catalog mapping.");
    }

    private void ValidateNativeRangedActor(
        AuthoritativeCombatTarget target,
        AuthoritativeNativePopulationBindings bindings)
    {
        var isLiveActor = bindings.LiveNativeAis.TryGetValue(target.EntityId, out var nativeAi)
            && nativeAi == target.NativeAi;
        if ((!isLiveActor && !IsActiveNativeCatacombsReservedRangedSkeleton(target, bindings))
            || target.HitPointsQ6 <= 0
            || target.IsMoving
            || target.NativeMeleeCursor is not null
            || HasNativeMonsterPhase(target.EntityId)
            || nativeInitialSpecialStand.TryGetValue(target.EntityId, out var emergence) && !emergence.Completed)
            throw new InvalidDataException("A pending Catacombs ranged action changed actor state or overlaps another native mode owner.");
    }

    private bool IsActiveNativeCatacombsReservedRangedSkeleton(
        AuthoritativeCombatTarget target,
        AuthoritativeNativePopulationBindings bindings)
    {
        if (target.NativeAi != "SkeletonRanged"
            || target.NativeInitialization is not { InitialState.Ai: 3 } initialization)
            return false;

        var barrel = CaptureNativeBarrels()?.SingleOrDefault(value => value.LinkedMonsterEntityId == target.EntityId);
        if (barrel is not null)
            return barrel.ActorState == DiabloNativeBarrelActorState.Active
                && bindings.GetNativeBarrelReservation(barrel.ObjectSlot) == initialization
                && bindings.IsNativeBarrelReservationSpawned(barrel.LinkedMonsterSlot, target.EntityId, this);

        var sarcophagus = CaptureNativeSarcophagi()?.SingleOrDefault(value =>
            value.LinkedMonsterEntityId == target.EntityId);
        return sarcophagus is not null
            && sarcophagus.ActorState == DiabloNativeSarcophagusActorState.Active
            && bindings.GetPreSpawnReservation(sarcophagus.ObjectSlot) == initialization
            && bindings.IsSarcophagusReservationSpawned(sarcophagus.LinkedMonsterSlot, target.EntityId, this);
    }

    private void ValidateNativeRangedMissileCoverage(
        AuthoritativeNativePopulationBindings bindings,
        AuthoritativeMonsterMissileCatalog missiles)
    {
        foreach (var (entityId, nativeAi) in bindings.LiveNativeAis) {
            if (nativeAi is not ("SkeletonRanged" or "GoatRanged" or "Acid" or "Magma" or "AcidUnique"))
                continue;
            // The admitted roster keeps killed actors; their retained corpse is the binding's death check.
            if (!CombatTargets.ContainsKey(entityId)
                && Corpses.TryGetValue(entityId, out var corpse) && corpse.LevelId == bindings.LevelId)
                continue;
            if (!CombatTargets.TryGetValue(entityId, out var target)
                || target.LevelId != bindings.LevelId
                || target.NativeAi != nativeAi
                || !missiles.TryGet(nativeAi, target.MonsterId, out var missile)
                || missile.NativeAi != nativeAi
                || (!AuthoritativeNativeRangedAction.IsSupportedOrdinaryController(target, missile)
                    && !AuthoritativeNativeRangedAction.IsSupportedSpecialController(target, missile)))
                throw new InvalidDataException("A live Catacombs ranged actor lacks its exact supported missile mapping.");
        }

        var linkedSkeletonReservations = bindings.CreateInitialNativeBarrelStates()
            .Where(value => value.LinkedMonsterEntityId != 0)
            .Select(value => bindings.GetNativeBarrelReservation(value.ObjectSlot))
            .Concat(bindings.CreateInitialNativeSarcophagusStates()
                .Where(value => value.LinkedMonsterEntityId != 0)
                .Select(value => bindings.GetPreSpawnReservation(value.ObjectSlot)))
            .DistinctBy(value => value.Binding.NativeSlot);
        foreach (var reservation in linkedSkeletonReservations.Where(value => value.InitialState.Ai == 3)) {
            if (!missiles.TryGet("SkeletonRanged", reservation.Binding.ContentMonsterId, out var missile)
                || missile.NativeAi != "SkeletonRanged"
                || missile.MissileId != "Arrow"
                || missile.AttackMode != AuthoritativeMonsterRangedAttackMode.Ranged
                || missile.ProjectileBehavior != AuthoritativeProjectileBehavior.MonsterArrow
                || missile.SpellId != 0)
                throw new InvalidDataException("A reserved Catacombs SkeletonRanged actor lacks its exact Arrow mapping.");
        }
    }
}
