using System.Text.Json;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    /** First-entry preparation never mutates an already-running native world. */
    internal sealed record NativeDungeonFloorAdmission(
        DiabloWorldState Floor,
        AuthoritativeNativeDungeonFloorBuild Build,
        AuthoritativeCathedralItemRuntime Items,
        string? ExpectedWorld,
        string? ExpectedFloor,
        string? ExpectedItems,
        IReadOnlyList<AuthoritativePlayerState> Participants,
        string? ExpectedParticipants);

    internal static DiabloWorldState CreateNativeDungeonFloor(
        AuthoritativeNativeDungeonFloorBuild build,
        AuthoritativeItemCatalog items,
        AuthoritativeSpellCatalog spells,
        AuthoritativeMonsterMissileCatalog missiles,
        IReadOnlyList<AuthoritativeNativeRangedAction>? rangedActions = null,
        IReadOnlyList<AuthoritativeCatacombsDoorState>? savedDoors = null,
        DiabloCathedralItemCheckpoint? savedItems = null)
        => CreateNativeDungeonFloorCore(build, items, spells, missiles, null, null, [], rangedActions, savedDoors, savedItems);

    private static DiabloWorldState CreateNativeDungeonFloorCore(
        AuthoritativeNativeDungeonFloorBuild build,
        AuthoritativeItemCatalog items,
        AuthoritativeSpellCatalog spells,
        AuthoritativeMonsterMissileCatalog missiles,
        AuthoritativeNativeTownCatalog? town,
        DiabloNativeTownCheckpoint? townState,
        IEnumerable<AuthoritativeLevel> townLevels,
        IReadOnlyList<AuthoritativeNativeRangedAction>? rangedActions = null,
        IReadOnlyList<AuthoritativeCatacombsDoorState>? savedDoors = null,
        DiabloCathedralItemCheckpoint? savedItems = null)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(missiles);
        missiles.ValidateSpellReferences(spells);
        var owner = build.Owner;
        var backing = new AuthoritativeWorld();
        foreach (var level in townLevels)
            backing.AddLevel(level);
        backing.AddLevel(owner.CreateBackingLevel());
        var floor = new DiabloWorldState(town, townState, backing,
            combatTargets: build.Monsters.SharedRuntime.Records.Where(row => row.Target is not null)
                .Select(row => row.Target!).ToArray(), objects: build.Objects,
            deferCohortInitialization: true) {
            nativePopulationPolicy = owner,
            nativePopulationParticipantClassId = build.CharacterClassId,
        };
        floor.deferCohortInitialization = false;
        floor.RebuildProjectedGeometry();
        if (savedDoors is not null) foreach (var door in savedDoors) {
            if (!floor.Objects.TryGetValue(door.EntityId, out var value))
                throw new InvalidDataException("A restored native door is not on its generated floor.");
            value.AnimationFrame = door.AnimationFrame;
            value.MissilePassable = door.MissFlag;
        }
        build.BindDoors(floor, savedDoors);
        floor.ConfigureNativeMonsterPhases(build.Monsters);
        floor.ConfigureNativeRangedActions(owner, missiles, rangedActions);
        floor.ConfigureNativePopulationBindings(owner, build.Items, build.Monsters.SharedRuntime.MetadataFingerprint);
        floor.ConfigureNativeFamilyItems(build.Items, savedItems, [owner], items, spells, publishRestoredPool: savedItems is not null);
        floor.ValidateNativePopulationState([]);
        return floor;
    }

    /** Cold candidates may restore a populated family before its routes are installed. Never publishes a warp. */
    internal void MaterializeNativeDungeonBackingForRestore(AuthoritativeNativeDungeonFloorBuild build)
    {
        if (World is null || !HasNativePopulation || NativePopulationForLevel(build.Owner.LevelId) is not null)
            throw new InvalidOperationException("Native backing materialization requires an unentered family floor.");
        if (World.ContainsLevel(build.Owner.LevelId)) return;
        World.AddLevel(build.Owner.CreateBackingLevel());
        RebuildProjectedGeometry();
    }

    internal NativeDungeonFloorAdmission PrepareNativeDungeonFloorAdmission(
        AuthoritativeNativeDungeonFloorBuild build,
        AuthoritativeItemCatalog items,
        AuthoritativeSpellCatalog spells,
        AuthoritativeMonsterMissileCatalog missiles,
        IReadOnlyList<AuthoritativePlayerState> participants,
        bool verifyAtCommit = true)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(participants);
        var owner = build.Owner;
        var levelId = owner.LevelId;
        if (World is null || cathedralItems is null || !HasNativePopulation
            || nativePopulationParticipantClassId != build.CharacterClassId
            || NativePopulationForLevel(levelId) is not null || !World.ContainsLevel(levelId)
            || participants.Count > 1 || participants.Any(value => value.CharacterClassId != build.CharacterClassId))
            throw new InvalidOperationException("A new Catacombs floor requires an existing class-bound run and at most one participant.");
        // A cold restore regenerates a retained floor from its saved entry with no participant.
        foreach (var player in participants)
            RequireDungeonEntrant(build, player);
        ValidateNativePopulationState(participants);
        if (HasEntitiesOnNativeAdmissionLevel(levelId))
            throw new InvalidDataException("A first Catacombs entry cannot replace existing floor entities.");
        build.ValidateDoors(this);
        ArgumentNullException.ThrowIfNull(missiles);
        var missileBindings = missiles.Definitions
            .Select(AuthoritativeNativeRangedAction.ComputeMissileMappingFingerprint).Order().ToArray();
        if (LevelValues(state => state.RangedMissiles).Any(entry => !entry.Value.Definitions
                .Select(AuthoritativeNativeRangedAction.ComputeMissileMappingFingerprint).Order()
                .SequenceEqual(missileBindings)))
            throw new InvalidDataException("A Catacombs run cannot change its trusted ranged mappings.");
        var floor = CreateNativeDungeonFloorCore(build, items, spells, missiles, nativeTownCatalog,
            CaptureNativeTown(), World.Levels.Where(level => level.LevelId == 0));
        var identities = owner.BoundEntityIds.Concat(floor.WorldItems.Keys).ToArray();
        if (identities.Distinct().Count() != identities.Length
            || identities.Any(id => IsEntityIdOccupied(id) || participants.Any(value => value.EntityId == id)))
            throw new InvalidDataException("A Catacombs floor reused an entity or dormant reservation.");
        var current = CaptureCathedralItems()!;
        if (!current.UniqueItemFlags.ToHashSet().SetEquals(build.InitialUniqueItemFlags))
            throw new InvalidDataException("A Catacombs floor was generated without the run's complete prior unique history.");
        var old = cathedralItems.Profile;
        if (old.MetadataFingerprint != build.Items.MetadataFingerprint
            || old.MonsterCatalog.Fingerprint != build.Items.MonsterCatalog.Fingerprint
            || !old.UniqueDefinitions.SequenceEqual(build.Items.UniqueDefinitions)
            || !old.NativeSpellBindings!.OrderBy(pair => pair.Key)
                .SequenceEqual(build.Items.NativeSpellBindings!.OrderBy(pair => pair.Key)))
            throw new InvalidDataException("Native floors require the same validated item, spell and actor catalogs.");
        var owners = NativePopulationOwners.Append(owner).OrderBy(value => value.LevelId).ToArray();
        var (profile, checkpoint) = CombineFloorItems(old, current,
            build.Items, AuthoritativeNativePopulationBindings.ComputeFamilyItemGenerationFingerprint(owners));
        var combined = new AuthoritativeCathedralItemRuntime(profile, checkpoint, items.NativeGoldStackMetadata,
            owners.ToDictionary(value => value.LevelId, value => value.ItemFamilyContext));
        if (!verifyAtCommit)
            return new(floor, build, combined, null, null, null, participants.ToArray(), null);
        return new(floor, build, combined, CaptureNativeFamilyAdmissionState(this),
            CaptureNativeFamilyAdmissionState(floor), CaptureNativeAdmissionItems(combined),
            participants.ToArray(), CaptureNativeAdmissionParticipants(participants));
    }

    private static void RequireDungeonEntrant(AuthoritativeNativeDungeonFloorBuild build, AuthoritativePlayerState player)
    {
        var hero = build.Hero;
        if (player.Life <= 0 || player.Life != build.LifeCurrentQ6
            || player.BaseLifeMaximum != hero.MaximumLifeBase
            || player.BaseManaMaximum != hero.MaximumManaBase || player.LightRadius != hero.LightRadius
            || player.FuturePositionX != hero.PreEntryFuture.X || player.FuturePositionY != hero.PreEntryFuture.Y)
            throw new InvalidDataException("The prepared Catacombs hero no longer matches the entering participant.");
        foreach (var item in player.Inventory.Select(value => value.State)
                .Concat(player.Equipment.Select(value => value.State))
                .Concat(player.Belt.Select(value => value.State))
                .Concat(player.HeldItem is { } held ? [held.State] : [])) {
            if (!build.Items.ItemBindings.TryGetValue(item.ItemIndex, out var binding)
                || binding.StableItemId != item.StableItemId)
                throw new InvalidDataException("A Catacombs entry cannot admit an unbound carried item.");
        }
    }

    /** Rechecks every mutable owner and destination map before the first live write. */
    internal void CommitNativeDungeonFloorAdmission(NativeDungeonFloorAdmission admission)
    {
        ArgumentNullException.ThrowIfNull(admission);
        var floor = admission.Floor;
        var owner = admission.Build.Owner;
        var levelId = owner.LevelId;
        var liveIds = floor.CombatTargets.Keys.Concat(floor.Objects.Keys).Concat(floor.WorldItems.Keys)
            .Concat(floor.Corpses.Keys).Concat(floor.Projectiles.Keys).Concat(floor.Portals.Keys).ToArray();
        if (World is null || !World.ContainsLevel(levelId) || NativePopulationForLevel(levelId) is not null
            || liveIds.Distinct().Count() != liveIds.Length || HasEntitiesOnNativeAdmissionLevel(levelId)
            || liveIds.Concat(owner.BoundEntityIds).Any(id => IsEntityIdOccupied(id)
                || admission.Participants.Any(player => player.EntityId == id))
            || admission.ExpectedWorld is not null
                && (CaptureNativeAdmissionParticipants(admission.Participants) != admission.ExpectedParticipants
                    || CaptureNativeFamilyAdmissionState(this) != admission.ExpectedWorld
                    || CaptureNativeFamilyAdmissionState(floor) != admission.ExpectedFloor
                    || CaptureNativeAdmissionItems(admission.Items) != admission.ExpectedItems))
            throw new InvalidOperationException("A prepared Catacombs floor is stale.");
        RequireAdoptableLevelStates(floor);
        AdoptFloorEntities(floor, apply: false);
        var replacement = owner.CreateBackingLevel();
        var geometry = new AuthoritativeWorld();
        foreach (var level in World.Levels)
            geometry.AddLevel(level);
        geometry.ReplaceLevel(replacement);
        // All throwing validation is complete. Only validated dictionary copies follow.
        World.ReplaceLevel(replacement);
        projectedLevels[levelId] = floor.projectedLevels[levelId];
        AdoptFloorEntities(floor, apply: true);
        AdoptLevelStates(floor);
        cathedralItems = admission.Items;
    }

    private bool HasEntitiesOnNativeAdmissionLevel(uint levelId)
        => CombatTargets.Values.Any(value => value.LevelId == levelId)
            || Objects.Values.Any(value => value.LevelId == levelId)
            || WorldItems.Values.Any(value => value.LevelId == levelId)
            || Corpses.Values.Any(value => value.LevelId == levelId)
            || Projectiles.Values.Any(value => value.LevelId == levelId)
            || Portals.Values.Any(value => value.SourceLevelId == levelId || value.DestinationLevelId == levelId);

    /** Checks (apply false) or copies a detached floor's entities and entity-keyed native state. */
    private void AdoptFloorEntities(DiabloWorldState floor, bool apply)
    {
        static void Adopt<T>(Dictionary<uint, T> live, Dictionary<uint, T> incoming, bool apply)
        {
            if (!apply && incoming.Keys.Any(live.ContainsKey))
                throw new InvalidOperationException("A prepared floor's entity state collides with live state.");
            foreach (var entry in apply ? incoming : [])
                live.Add(entry.Key, entry.Value);
        }
        Adopt(CombatTargets, floor.CombatTargets, apply);
        Adopt(Objects, floor.Objects, apply);
        Adopt(WorldItems, floor.WorldItems, apply);
        Adopt(nativeSarcophagiByEntityId, floor.nativeSarcophagiByEntityId, apply);
        Adopt(nativeBarrelsByEntityId, floor.nativeBarrelsByEntityId, apply);
        Adopt(nativeTrapsByEntityId, floor.nativeTrapsByEntityId, apply);
        Adopt(nativeInitialSpecialStand, floor.nativeInitialSpecialStand, apply);
        Adopt(cathedralDoors, floor.cathedralDoors, apply);
        Adopt(nativeCatacombsDoorsByEntityId, floor.nativeCatacombsDoorsByEntityId, apply);
        Adopt(nativeMonsterPhases, floor.nativeMonsterPhases, apply);
        Adopt(nativeRangedActions, floor.nativeRangedActions, apply);
        Adopt(nativeArrows, floor.nativeArrows, apply);
    }

    private static string CaptureNativeAdmissionItems(AuthoritativeCathedralItemRuntime items)
        => JsonSerializer.Serialize(new { items.Profile, Checkpoint = items.CaptureCheckpoint() });

    private static string CaptureNativeAdmissionParticipants(IReadOnlyList<AuthoritativePlayerState> participants)
        => JsonSerializer.Serialize(participants);

    private static string CaptureNativeFamilyAdmissionState(DiabloWorldState floor)
    {
        floor.ValidateNativePopulationState([]);
        return AuthoritativeCathedralNativeProgression.ComputeFingerprint(new {
            Backing = floor.World!.Levels.OrderBy(level => level.LevelId).Select(level => new {
                State = CaptureCohortLevel(level), Special = level.NativeSpecialLayer,
            }).ToArray(),
            Effective = floor.projectedLevels.OrderBy(entry => entry.Key).Select(entry => new {
                State = CaptureCohortLevel(entry.Value), Special = entry.Value.NativeSpecialLayer,
            }).ToArray(),
            Owners = floor.NativePopulationOwners.OrderBy(owner => owner.LevelId)
                .Select(owner => new { owner.Family, owner.LevelId, owner.Fingerprint }).ToArray(),
            Town = floor.CaptureNativeTown(), C1Doors = floor.CaptureCathedralDoorObjects(),
            C2Doors = floor.CaptureNativeCatacombsDoorStates(),
            Phases = floor.CaptureNativeMonsterPhases(),
            Ranged = floor.CaptureNativeRangedActions(),
            Arrows = floor.CaptureNativeArrows(),
            RangedLevels = floor.LevelValues(state => state.RangedMissiles).Select(row => row.Key).Order().ToArray(),
            RangedMappings = floor.LevelValues(state => state.RangedMissiles).OrderBy(row => row.Key)
                .Select(row => new { LevelId = row.Key, Definitions = row.Value.Definitions
                    .OrderBy(value => value.NativeAi, StringComparer.Ordinal).ThenBy(value => value.MonsterId).ToArray() }).ToArray(),
            Actors = floor.CombatTargets.OrderBy(entry => entry.Key).Select(entry => new {
                entry.Key, State = entry.Value.CaptureCohortState(), entry.Value.NativeInitialization,
            }).ToArray(),
            Objects = floor.Objects.OrderBy(entry => entry.Key).Select(entry => DiabloSimulation.CaptureObject(entry.Value)).ToArray(),
            Items = floor.CaptureCathedralItems(), ItemProfile = floor.cathedralItems?.Profile,
            Sarcophagi = floor.CaptureNativeSarcophagi(), Barrels = floor.CaptureNativeBarrels(),
            Traps = floor.CaptureNativeTraps(), Emergence = floor.CaptureNativeInitialSpecialStand(),
            Projectiles = floor.Projectiles.OrderBy(entry => entry.Key).ToArray(),
            Corpses = floor.Corpses.OrderBy(entry => entry.Key).ToArray(),
            Portals = floor.Portals.OrderBy(entry => entry.Key).ToArray(),
            Quests = floor.Quests.OrderBy(entry => entry.Key).ToArray(),
        });
    }
}
