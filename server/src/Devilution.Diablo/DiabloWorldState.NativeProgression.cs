namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    private AuthoritativeCathedralNativeProgression? nativeProgression;

    internal bool HasNativeProgression => nativeProgression is not null;
    internal AuthoritativeNativeCampaign? NativeCampaign { get; }
    internal string? NativeProgressionFingerprint => nativeProgression?.Fingerprint;
    internal Func<DiabloContentActivation>? NativeProgressionFreshActivation => nativeProgression?.FreshActivation;
    internal int NativeProgressionCohortFormatVersion
        => nativeProgression?.CohortFormatVersion
            ?? throw new InvalidOperationException("Native progression is not configured.");
    internal bool SupportsNativeTargetCellPathing
        => nativeProgression?.CohortFormatVersion is DiabloCohortState.NativeDepthProgressionFormatVersion
            or DiabloCohortState.NativeTownProgressionFormatVersion or DiabloCohortState.NativeCatacombsProgressionFormatVersion;
    internal int NativePopulationDepth(uint levelId)
        => NativePopulationForLevel(levelId)?.Depth
            ?? throw new InvalidDataException("Native gameplay requires its exact owned floor depth.");

    internal void ConfigureNativeProgression(AuthoritativeCathedralNativeProgression? definition)
    {
        if (definition is null) return;
        if (nativeProgression is not null || nativePopulationPolicy is null || cathedralItems is null)
            throw new InvalidOperationException("A native run is configured once after its initial population and item owner.");
        nativeProgression = definition;
    }

    internal bool CanEnterNativePopulationLevel(uint levelId)
        => AllowsNativePopulationLevel(levelId) || nativeProgression?.Supports(levelId) == true;

    /** A prepared first entry of either native family; exactly one admission is set. */
    internal sealed record NativeProgressionAdmission(NativeFloorAdmission? Cathedral, NativeDungeonFloorAdmission? Dungeon)
    {
        internal DiabloWorldState Floor => Cathedral?.Floor ?? Dungeon!.Floor;
        internal uint FinalRandomState => Cathedral?.Build.Generated.Population.FinalRandomState
            ?? Dungeon!.Build.FinalRandomState;
        internal uint LevelId => Cathedral?.Build.Policy.LevelId ?? Dungeon!.Build.Owner.LevelId;
        internal string GenerationFingerprint => Cathedral?.Build.Policy.Fingerprint ?? Dungeon!.Build.Fingerprint;
    }

    internal (NativeProgressionAdmission Admission, DiabloNativeFloorEntry Entry)? PrepareNativeProgressionEntry(
        AuthoritativePlayerState player, uint levelId, IReadOnlyList<AuthoritativePlayerState> players,
        AuthoritativeItemCatalog items, AuthoritativeSpellCatalog spells, AuthoritativeCatacombsEntry? firstEntry = null,
        bool verifyAtCommit = true)
    {
        if (AllowsNativePopulationLevel(levelId) || nativeProgression is null)
            return null;
        if (nativeProgression.IsDungeonFamily(levelId)) {
            var catacombs = nativeProgression.PrepareDungeon(levelId, player, cathedralItems!.UniqueItemFlags, firstEntry);
            return (new(null, PrepareNativeDungeonFloorAdmission(catacombs.Build, items, spells,
                nativeProgression.DungeonMissiles!, players, verifyAtCommit)), catacombs.Entry);
        }
        var prepared = nativeProgression.Prepare(levelId, player, cathedralItems!.UniqueItemFlags);
        var door = nativeProgression.GetDoor(levelId, cathedralDoorCatalog!);
        var admission = PrepareNativeFloorAdmission(prepared.Build, door, items, spells, players, verifyAtCommit);
        RequireNativeCarriedItemBindings(player, admission.Items);
        return (new(admission, null), prepared.Entry);
    }

    private static void RequireNativeCarriedItemBindings(AuthoritativePlayerState player, AuthoritativeCathedralItemRuntime items)
    {
        // Native SpawnWitch keeps IDI_MANA/FULLMANA/PORTAL (25/30/27), aliases of drop rows 79/80/98.
        // Resolve through the same trusted catalog as generation; never rewrite a carried item's IDidx.
        foreach (var item in player.Inventory.Select(value => value.State)
                     .Concat(player.Equipment.Select(value => value.State))
                     .Concat(player.Belt.Select(value => value.State))
                     .Concat(player.HeldItem is { } held ? [held.State] : [])) {
            _ = items.GetContentBinding(item.ItemIndex, item.StableItemId);
        }
    }

    /** Enters each floor of this throwaway run, as live first entries would; see WarmNativeFloorEntries. */
    internal void WarmNativeFloorEntries(AuthoritativeItemCatalog items, AuthoritativeSpellCatalog spells)
    {
        var definition = nativeProgression
            ?? throw new InvalidOperationException("Native progression is not configured.");
        for (var levelId = 2U; definition.Supports(levelId); levelId++) {
            var entry = definition.CreateWarmupEntry(levelId, nativePopulationParticipantClassId ?? 0,
                cathedralItems!.UniqueItemFlags);
            if (definition.IsDungeonFamily(levelId)) {
                var catacombs = definition.BuildDungeonEntry(entry);
                var floor = PrepareNativeDungeonFloorAdmission(catacombs.Build, items, spells,
                    definition.DungeonMissiles!, [], verifyAtCommit: false);
                CommitNativeProgressionEntry(new NativeProgressionAdmission(null, floor), catacombs.Entry);
                continue;
            }
            var cathedral = definition.BuildCathedralEntry(entry);
            var admission = PrepareNativeFloorAdmission(cathedral.Build,
                definition.GetDoor(levelId, cathedralDoorCatalog!), items, spells, [], verifyAtCommit: false);
            CommitNativeProgressionEntry(admission, cathedral.Entry);
        }
    }

    internal void CommitNativeProgressionEntry(NativeProgressionAdmission admission, DiabloNativeFloorEntry entry)
    {
        if (nativeProgression is null || FindLevelState(entry.LevelId)?.FloorEntry is not null
            || entry.LevelId != admission.LevelId
            || entry.GenerationFingerprint != admission.GenerationFingerprint)
            throw new InvalidOperationException("A native floor entry lost its configured run or immutable generation identity.");
        if (admission.Cathedral is { } cathedral)
            CommitNativeFloorAdmission(cathedral);
        else
            CommitNativeDungeonFloorAdmission(admission.Dungeon!);
        Bind(ref LevelStateFor(entry.LevelId).FloorEntry, CopyFloorEntry(entry));
        MarkCatacombsZharUnavailableIfNoLibrary(entry.LevelId);
    }

    internal void CommitNativeProgressionEntry(NativeFloorAdmission admission, DiabloNativeFloorEntry entry)
        => CommitNativeProgressionEntry(new NativeProgressionAdmission(admission, null), entry);

    internal NativeProgressionRestoreContext CaptureNativeProgressionOwners(
        IReadOnlyList<AuthoritativeNativeDungeonFloorBuild>? catacombs = null)
    {
        var floors = (catacombs ?? []).OrderBy(build => build.Owner.LevelId).ToArray();
        if (!NativePopulationOwners.Where(owner => owner.UsesExtendedMonsterState)
                .Select(owner => owner.LevelId).Order().SequenceEqual(floors.Select(build => build.Owner.LevelId))
            || floors.Any(build => !ReferenceEquals(NativePopulationForLevel(build.Owner.LevelId), build.Owner)))
            throw new InvalidDataException("Native progression capture requires every admitted Catacombs floor build.");
        return new(NativePopulationOwners.Where(owner => !owner.UsesExtendedMonsterState)
                .Select(owner => owner.CathedralPolicy
                    ?? throw new InvalidDataException("Legacy progression cannot capture a different native family."))
                .OrderBy(policy => policy.LevelId).ToArray(), cathedralItems!.Profile,
            cathedralDoorCatalog!, World!.CaptureGeometryState()) { DungeonFloors = floors };
    }

    internal void RestoreNativeProgressionOwners(NativeProgressionRestoreContext owners,
        AuthoritativeCathedralNativeProgression definition, DiabloCohortState state)
    {
        foreach (var bindings in owners.Owners.Select(policy => policy.Bindings)
                     .Concat(owners.DungeonFloors.Select(build => build.Owner))) {
            var levelId = bindings.LevelId;
            ConfigureNativeSarcophagi(bindings, state.FormatVersion,
                state.NativeSarcophagi!.Where(value => Objects[value.EntityId].LevelId == levelId).ToArray());
            ConfigureNativeBarrels(bindings, state.FormatVersion,
                state.NativeBarrels!.Where(value => Objects[value.EntityId].LevelId == levelId).ToArray());
            ConfigureNativeTraps(bindings, state.FormatVersion,
                state.NativeTraps!.Where(value => value.Facts.LevelId == levelId).ToArray());
            ConfigureNativeInitialSpecialStand(bindings,
                state.NativeProgression!.InitialSpecialStand.Where(value => value.LevelId == levelId).ToArray());
        }
        // Doors rebind from the restored objects and effective geometry; the rest restores from format 12.
        var catacombs = state.NativeCatacombs;
        foreach (var build in owners.DungeonFloors) {
            var bindings = build.Owner;
            build.BindDoors(this,
                catacombs!.Doors.Where(value => value.LevelId == bindings.LevelId).ToArray());
            ConfigureNativeMonsterPhases(build.Monsters,
                catacombs!.MonsterPhases.Where(value => value.LevelId == bindings.LevelId).ToArray());
            ConfigureNativeRangedActions(bindings, definition.DungeonMissiles!,
                catacombs.RangedActions.Where(value => value.LevelId == bindings.LevelId).ToArray());
            RestoreNativeArrows(bindings, catacombs.Arrows.Where(value => value.LevelId == bindings.LevelId).ToArray());
        }
        // The Steel Tome frame is already restored. Its Hell owner can now rebuild the open armory.
        RefreshHellQuestGeometry();
        RefreshBetrayerGate();
        nativePopulationLifecycleConfigured = true;
        // Item restoration follows this method; configure the run after that boundary.
        nativeProgression = definition;
        foreach (var set in definition.SetLevels)
            RefreshSetLevel(set.Dungeon.Rule.LevelId, resync: true);
        foreach (var entry in state.NativeProgression!.Entries)
            Bind(ref LevelStateFor(entry.LevelId).FloorEntry, CopyFloorEntry(entry));
    }

    private static DiabloNativeFloorEntry CopyFloorEntry(DiabloNativeFloorEntry entry)
        => entry with { InitialUniqueItemFlags = entry.InitialUniqueItemFlags.ToArray() };

    internal IReadOnlyList<DiabloNativeFloorEntry>? CaptureNativeFloorEntries()
        => nativeProgression is null ? null : LevelValues(state => state.FloorEntry).Select(entry => entry.Value)
            .OrderBy(entry => entry.LevelId).Select(CopyFloorEntry).ToArray();
}
