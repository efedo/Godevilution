namespace Devilution.Diablo;

public sealed partial class DiabloSimulation
{
    private static DiabloSimulationOptions PrepareNativeProgressionCohortOptions(
        DiabloSimulationOptions options, DiabloCohortState state)
    {
        if (state.FormatVersion is not (DiabloCohortState.NativeProgressionFormatVersion
                or DiabloCohortState.NativeDepthProgressionFormatVersion or DiabloCohortState.NativeTownProgressionFormatVersion
                or DiabloCohortState.NativeCatacombsProgressionFormatVersion)) {
            if (options.NativeProgression is not null)
                throw new InvalidDataException("The native progression profile requires its separate cohort schema.");
            return options;
        }
        var savedQuestMode = state.NativeProgression?.QuestMode;
        if (options.NativeProgression?.Campaign?.Mode != savedQuestMode) {
            var activateCampaign = options.NativeProgression?.CampaignActivation
                ?? throw new InvalidDataException("The profile cannot activate the saved native campaign.");
            options = activateCampaign(savedQuestMode).TrustedOptions
                ?? throw new InvalidDataException("Native campaign activation omitted trusted construction inputs.");
        }
        // A newly installed family may follow several older run definitions (L16 -> L12 -> L8).
        // Bound the compatibility search by the declared family count; never relax a fingerprint fence.
        if (state.NativeProgression is { } saved) {
            var previous = options;
            for (var i = 0; i < Devilution.Domain.NativeDungeonFamilies.All.Count
                && previous.NativeProgression is { } run; i++) {
                if (run.Fingerprint == saved.RunFingerprint) {
                    options = previous;
                    break;
                }
                // Command-log replay restores a checkpoint through this same factory.
                var restored = EarlierCampaigns(run)
                    .FirstOrDefault(candidate => candidate.NativeProgression?.Fingerprint == saved.RunFingerprint);
                if (restored is not null) {
                    options = restored;
                    break;
                }
                if (run.LegacyActivation is not { } legacy)
                    break;
                previous = legacy().TrustedOptions!;
            }
        }
        if (options.NativeProgression?.FreshActivation is not { } activate
            || options.NativeProgression.CohortFormatVersion != state.FormatVersion
            || state.NativeProgression?.RunFingerprint != options.NativeProgression.Fingerprint)
            throw new InvalidDataException("A native progression cohort requires the exact validated run definition.");
        // The visited-floor aggregate identity is regenerated below; every other
        // active configuration fence must pass before replacing construction inputs.
        ValidateCohortConfiguration(options, state.Configuration with {
            CathedralItemGenerationFingerprint = (options.NativeProgressionRestore?.Items
                ?? options.NativeCathedralItems)?.GenerationFingerprint,
        });
        // Fresh activation reconstructs trusted immutable provenance from content. It never
        // borrows an initial target, store or geometry object already advanced by a live run.
        var fresh = activate();
        var trusted = fresh.TrustedOptions
            ?? throw new InvalidDataException("Fresh native run activation omitted trusted construction inputs.");
        var definition = trusted.NativeProgression!;
        if (definition.Fingerprint != state.NativeProgression.RunFingerprint)
            throw new InvalidDataException("Fresh native run activation changed its stable identity.");
        var catacombs = new List<AuthoritativeNativeDungeonFloorBuild>();
        foreach (var entry in state.NativeProgression.Entries) {
            if (definition.IsDungeonFamily(entry.LevelId)) {
                var build = definition.RestoreDungeon(entry);
                fresh.Simulation.WorldState.MaterializeNativeDungeonBackingForRestore(build);
                var floor = fresh.Simulation.WorldState.PrepareNativeDungeonFloorAdmission(build,
                    trusted.Items!, trusted.Spells!, definition.DungeonMissiles!, []);
                fresh.Simulation.WorldState.CommitNativeProgressionEntry(new DiabloWorldState.NativeProgressionAdmission(null, floor), entry);
                catacombs.Add(build);
                continue;
            }
            var generated = definition.Restore(entry);
            var door = definition.GetDoor(entry.LevelId, trusted.CathedralDoors!);
            var admission = fresh.Simulation.WorldState.PrepareNativeFloorAdmission(generated, door,
                trusted.Items!, trusted.Spells!, []);
            fresh.Simulation.WorldState.CommitNativeProgressionEntry(admission, entry);
        }
        fresh.Simulation.WorldState.RegenerateNativeTownForCohort(state.NativeTown);
        trusted.NativeTownRestore = state.NativeTown;
        trusted.NativeProgressionRestore = fresh.Simulation.WorldState.CaptureNativeProgressionOwners(catacombs);
        return trusted;
    }

    private static IEnumerable<DiabloSimulationOptions> EarlierCampaigns(AuthoritativeCathedralNativeProgression run)
    {
        if (run.BeforeBetrayer is { } withoutBetrayer) yield return withoutBetrayer().TrustedOptions!;
        if (run.BeforeSetLevels is { } withoutSetLevels) yield return withoutSetLevels().TrustedOptions!;
        if (run.BeforeLeoricQuestSplit is { } withoutSplit) yield return withoutSplit().TrustedOptions!;
        if (run.BeforeCatacombsQuests is not { } withoutCatacombs) yield break;
        var earlier = withoutCatacombs().TrustedOptions!;
        yield return earlier;
        if (earlier.NativeProgression?.BeforeLeoricQuestSplit is { } originalQ2)
            yield return originalQ2().TrustedOptions!;
    }
}
