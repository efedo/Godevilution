using Devilution.Domain;
namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    private readonly Dictionary<uint, AuthoritativeNativeArrowState> nativeArrows = [];

    internal IReadOnlyList<AuthoritativeNativeArrowState> CaptureNativeArrows()
        => CaptureNativeArrowsCore(null);

    internal bool HasNativeArrow(uint projectileEntityId)
        => nativeArrows.ContainsKey(projectileEntityId);

    internal IReadOnlyList<AuthoritativeNativeArrowState> CaptureNativeArrows(uint levelId)
        => CaptureNativeArrowsCore(levelId);

    private IReadOnlyList<AuthoritativeNativeArrowState> CaptureNativeArrowsCore(uint? levelId)
    {
        var values = nativeArrows.Values
            .Where(value => levelId is null || value.LevelId == levelId)
            .OrderBy(value => value.LevelId)
            .ThenBy(value => value.ProjectileEntityId)
            .ToArray();
        var snapshots = new AuthoritativeNativeArrowState[values.Length];
        for (var index = 0; index < values.Length; index++) {
            var value = values[index];
            ValidateNativeArrow(value);
            if (CombatTargets.TryGetValue(value.SourceEntityId, out var source)) {
                var bindings = NativePopulationForLevel(value.LevelId)
                    ?? throw new InvalidDataException("A live Catacombs Arrow source lost its floor owner.");
                value.ValidateSourceIdentity(source, bindings);
                // Snapshot the latest live facts without mutating the world's flight registry.
                value = value.RefreshSource(source);
                value.ValidateSource(source, bindings);
            }
            snapshots[index] = value with { };
        }
        return Array.AsReadOnly(snapshots);
    }

    internal void ValidateNativeArrows(AuthoritativeNativePopulationBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        if (!bindings.UsesExtendedMonsterState
            || !bindings.ItemFamilyContext.Descriptor.Contains(bindings.Depth)
            || NativePopulationForLevel(bindings.LevelId) is not { } current
            || !ReferenceEquals(current, bindings))
            throw new InvalidDataException("Native Catacombs Arrows require their exact admitted floor owner.");

        foreach (var arrow in nativeArrows.Values.Where(value => value.LevelId == bindings.LevelId))
            ValidateNativeArrow(arrow, bindings);

        // Native monster missiles carry their own state; only C2 Arrow flights need the floor owner.
        foreach (var projectile in Projectiles.Values.Where(value => value.LevelId == bindings.LevelId
                     && value.Behavior == AuthoritativeProjectileBehavior.MonsterArrow
                     && value.NativeMonsterMissile is null)) {
            if (!nativeArrows.TryGetValue(projectile.EntityId, out var arrow)
                || arrow.SourceEntityId != projectile.SourceEntityId)
                throw new InvalidDataException("A Catacombs MonsterArrow projectile has no exact private flight owner.");
        }
    }

    internal void RegisterNativeArrow(
        AuthoritativeProjectile projectile,
        AuthoritativeCombatTarget source,
        AuthoritativeNativeRangedAction action,
        AuthoritativeMonsterMissileDefinition missile,
        int direction16)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(missile);
        var bindings = RequireNativeRangedBindings(source);
        if (NativeRangedMissiles(bindings.LevelId) is null
            || nativePopulationParticipantClassId is not (0 or 1 or 2)
            || Projectiles.ContainsKey(projectile.EntityId)
            || nativeArrows.ContainsKey(projectile.EntityId)
            || projectile.LevelId != bindings.LevelId
            || NativeRangedMissiles(bindings.LevelId) is not { } configured
            || !configured.TryGet(source.NativeAi ?? string.Empty, source.MonsterId, out var configuredMissile)
            || AuthoritativeNativeRangedAction.ComputeMissileMappingFingerprint(configuredMissile)
                != AuthoritativeNativeRangedAction.ComputeMissileMappingFingerprint(missile))
            throw new InvalidDataException("A native Catacombs Arrow cannot be registered outside its exact configured owner.");

        var state = AuthoritativeNativeArrowState.Create(source, projectile, action, missile,
            bindings, checked((int)nativePopulationParticipantClassId.Value), direction16);
        ValidateNativeArrow(state, bindings, projectileOverride: projectile,
            requireRegistered: false);
        Projectiles.Add(projectile.EntityId, projectile);
        nativeArrows.Add(projectile.EntityId, state);
    }

    /** Rebinds saved in-flight Arrows to their restored projectiles on a configured floor. */
    internal void RestoreNativeArrows(AuthoritativeNativePopulationBindings bindings,
        IReadOnlyList<AuthoritativeNativeArrowState> saved)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(saved);
        if (nativeArrows.Values.Any(value => value.LevelId == bindings.LevelId))
            throw new InvalidOperationException("Catacombs Arrows are restored once per owned floor.");
        foreach (var state in saved) {
            ValidateNativeArrow(state, bindings, requireRegistered: false);
            nativeArrows.Add(state.ProjectileEntityId, state with { });
        }
        ValidateNativeArrows(bindings);
    }

    internal bool TryGetNativeArrow(
        AuthoritativeProjectile projectile,
        out AuthoritativeNativeArrowState state)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        state = null!;
        if (!nativeArrows.TryGetValue(projectile.EntityId, out var current))
            return false;
        if (!Projectiles.TryGetValue(projectile.EntityId, out var liveProjectile)
            || !ReferenceEquals(projectile, liveProjectile))
            throw new InvalidDataException("A Catacombs Arrow cannot advance a detached projectile clone.");
        ValidateNativeArrow(current);
        state = current with { };
        return true;
    }

    internal void UpdateNativeArrow(
        AuthoritativeNativeArrowState state,
        AuthoritativeProjectile projectile)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(projectile);
        if (!nativeArrows.TryGetValue(state.ProjectileEntityId, out var existing)
            || !Projectiles.TryGetValue(projectile.EntityId, out var currentProjectile)
            || !ReferenceEquals(projectile, currentProjectile)
            || projectile.EntityId != state.ProjectileEntityId)
            throw new InvalidDataException("A Catacombs Arrow update is detached from its owned projectile.");
        ValidateNativeArrow(state, projectileOverride: projectile,
            expectedPreviousState: existing);
        nativeArrows[state.ProjectileEntityId] = state with { };
    }

    internal void RemoveNativeArrow(uint projectileEntityId)
    {
        nativeArrows.Remove(projectileEntityId);
        Projectiles.Remove(projectileEntityId);
    }

    /** Retains the source's last live native facts before its entity becomes a corpse. */
    internal void RefreshNativeArrowSource(AuthoritativeCombatTarget source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!CombatTargets.TryGetValue(source.EntityId, out var currentSource)
            || !ReferenceEquals(source, currentSource))
            throw new InvalidDataException("Catacombs Arrow source facts can only refresh from the exact live actor.");
        foreach (var projectileId in nativeArrows.Values
                     .Where(value => value.SourceEntityId == source.EntityId)
                     .Select(value => value.ProjectileEntityId)
                     .ToArray()) {
            var previous = nativeArrows[projectileId];
            if (source.LevelId != previous.LevelId
                || NativePopulationForLevel(previous.LevelId) is not { } bindings)
                throw new InvalidDataException("A Catacombs Arrow source moved outside its retained floor owner.");
            previous.ValidateSourceIdentity(source, bindings);
            var state = previous.RefreshSource(source);
            nativeArrows[projectileId] = state;
        }
    }

    private void ValidateNativeArrow(
        AuthoritativeNativeArrowState state,
        AuthoritativeNativePopulationBindings? expectedBindings = null,
        AuthoritativeProjectile? projectileOverride = null,
        bool requireRegistered = true,
        AuthoritativeNativeArrowState? expectedPreviousState = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.ValidateShape();
        var isRegistered = nativeArrows.TryGetValue(state.ProjectileEntityId, out var current);
        if (expectedPreviousState is not null) {
            if (!isRegistered || current != expectedPreviousState
                || !SameFlightIdentity(state, expectedPreviousState)
                || state.MissileDistance != expectedPreviousState.MissileDistance + 1
                || state.SourcePositionX != expectedPreviousState.SourcePositionX
                || state.SourcePositionY != expectedPreviousState.SourcePositionY
                || state.SourceMonsterLevel != expectedPreviousState.SourceMonsterLevel
                || state.SourceToHit != expectedPreviousState.SourceToHit
                || state.SourceMinimumDamage != expectedPreviousState.SourceMinimumDamage
                || state.SourceMaximumDamage != expectedPreviousState.SourceMaximumDamage
                || state.SourceIsPlayerMinion != expectedPreviousState.SourceIsPlayerMinion
                || state.SourceIsBerserked != expectedPreviousState.SourceIsBerserked)
                throw new InvalidDataException("A Catacombs Arrow update changed its frozen source or immutable flight identity.");
        } else if (requireRegistered ? !isRegistered || current != state : isRegistered) {
            throw new InvalidDataException("A Catacombs Arrow is detached from its exact registered flight state.");
        }

        if (NativePopulationForLevel(state.LevelId) is not { } bindings
            || expectedBindings is not null && !ReferenceEquals(expectedBindings, bindings)
            || !bindings.UsesExtendedMonsterState
            || bindings.Depth != state.Depth
            || bindings.Fingerprint != state.PopulationFingerprint
            || bindings.MonsterMetadataFingerprint != state.MetadataFingerprint
            || (int?)nativePopulationParticipantClassId != state.CharacterClassId
            || NativeRangedMissiles(state.LevelId) is not { } catalog
            || !catalog.TryGet(state.NativeAi, state.ContentMonsterId, out var missile)
            || missile.MissileId != "Arrow"
            || missile.ProjectileBehavior != AuthoritativeProjectileBehavior.MonsterArrow
            || missile.AttackMode != AuthoritativeMonsterRangedAttackMode.Ranged
            || missile.SpellId != 0
            || AuthoritativeNativeRangedAction.ComputeMissileMappingFingerprint(missile)
                != state.MissileMappingFingerprint)
            throw new InvalidDataException("A native Catacombs Arrow changed its floor, class, or missile mapping.");

        var projectile = projectileOverride
            ?? Projectiles.GetValueOrDefault(state.ProjectileEntityId)
            ?? throw new InvalidDataException("A native Catacombs Arrow lost its projectile before removal.");
        state.ValidateProjectile(projectile);
        if (CombatTargets.TryGetValue(state.SourceEntityId, out var source)) {
            // Source stats and position can change between a missile step and a
            // snapshot. They are refreshed on impact; validation here binds only
            // the immutable actor identity and native-slot provenance.
            state.ValidateSourceIdentity(source, bindings);
        } else if (!Corpses.TryGetValue(state.SourceEntityId, out var corpse)
            || corpse.LevelId != state.LevelId
            || corpse.PositionX != state.SourcePositionX || corpse.PositionY != state.SourcePositionY) {
            throw new InvalidDataException("A native Catacombs Arrow lost its live source without an exact retained corpse.");
        }
        if (!ContainsPosition(state.LevelId, projectile.TargetX, projectile.TargetY))
            throw new InvalidDataException("A native Catacombs Arrow has an effective destination outside its owned floor.");
    }

    private static bool SameFlightIdentity(
        AuthoritativeNativeArrowState candidate,
        AuthoritativeNativeArrowState previous)
        => candidate with {
            MissileDistance = previous.MissileDistance,
            LastCollisionTargetHash = previous.LastCollisionTargetHash,
            SourcePositionX = previous.SourcePositionX,
            SourcePositionY = previous.SourcePositionY,
            SourceMonsterLevel = previous.SourceMonsterLevel,
            SourceToHit = previous.SourceToHit,
            SourceMinimumDamage = previous.SourceMinimumDamage,
            SourceMaximumDamage = previous.SourceMaximumDamage,
            SourceIsPlayerMinion = previous.SourceIsPlayerMinion,
            SourceIsBerserked = previous.SourceIsBerserked,
        } == previous;
}
