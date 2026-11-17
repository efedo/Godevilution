using System.Reflection;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Domain;
using Devilution.Engine;

namespace Devilution.Tests;

/** Installs Hell's production pipeline into the existing public-table run; deliberately adds no Hell routes. */
internal static class HellRunTestFixture
{
    internal static DiabloContentActivation Activate(uint seed = 2)
    {
        var activation = CavesRunTestFixture.Activate(cavesSeed: 1);
        var options = activation.TrustedOptions!;
        var old = options.NativeProgression!;
        var template = activation.PlayerLoadouts.CreateTemplate("hell-host", 0, null, null, null, 0);
        var start = TsvTable.Parse(AuthoritativeCathedralNativeCharacterStart.TableName,
            "class_id\tclass_symbol\thero_base_life_maximum\thero_base_mana_maximum\thero_light_radius\thero_idle_frames\n"
            + $"0\twarrior\t{template.BaseLifeMaximum}\t{template.BaseManaMaximum}\t{template.CreatePlayer().LightRadius}\t10\n");
        var character = AuthoritativeCathedralNativeCharacterStart.Resolve(start, activation.PlayerClasses,
            activation.PlayerAnimations, activation.PlayerLoadouts);
        var hell = AuthoritativeHellNativePopulationBuilder.CreatePipeline(HellMetadataTestFixture.PopulationMetadata,
            seed, 0x13579BDF, character, options.NativeCathedralItems!.MonsterCatalog, activation.PlayerClasses,
            options.MonsterTypes!, options.Items!, options.Spells!, [], NativeShrineTestFixture.CreateProductionItemContent(true).Sidecars);
        var definition = new AuthoritativeCathedralNativeProgression(old.Fingerprint, activation.PlayerAnimations,
            entry => old.BuildCathedralEntry(entry).Build, 16, old.CohortFormatVersion,
            Enumerable.Range(1, 4).Select(id => id == 1 ? options.CathedralDoors!.Definitions.Single() : old.GetDoor((uint)id, options.CathedralDoors!)),
            dungeonFamilies: [new(NativeDungeonFamilies.Catacombs, entry => old.BuildDungeonEntry(entry).Build),
                new(NativeDungeonFamilies.Caves, entry => old.BuildDungeonEntry(entry).Build), hell]) {
            FreshActivation = () => Activate(seed), LegacyActivation = old.LegacyActivation, DungeonMissiles = old.DungeonMissiles,
        };
        // Replace construction-only definitions before any runtime or participant exists.
        // Immutable content, normal warp targets and all gameplay state remain those of the production activation.
        typeof(DiabloSimulationOptions).GetProperty("NativeProgression", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(options, definition);
        typeof(DiabloWorldState).GetField("nativeProgression", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(activation.Simulation.WorldState, definition);
        return activation;
    }

    internal static AuthoritativeNativeDungeonFloorBuild Enter(DiabloContentActivation activation, int depth)
    {
        var options = activation.TrustedOptions!;
        var run = options.NativeProgression!;
        var hero = options.NativeCathedralItems is not null
            ? activation.PlayerLoadouts.CreateTemplate("hell-host", 0, null, null, null, 0).CreatePlayer()
            : throw new InvalidDataException("Missing native item owner.");
        var entry = run.CreateWarmupEntry((uint)depth, 0, activation.Simulation.WorldState.CaptureCathedralItems()!.UniqueItemFlags.ToHashSet()) with {
            Hero = new(hero.BaseLifeMaximum, hero.BaseManaMaximum, hero.LightRadius, 10, new(0, 0), true, true),
            CatacombsLifeQ6 = hero.Life,
        };
        var prepared = run.BuildDungeonEntry(entry);
        var world = activation.Simulation.WorldState;
        world.MaterializeNativeDungeonBackingForRestore(prepared.Build);
        var floor = world.PrepareNativeDungeonFloorAdmission(prepared.Build, options.Items!, options.Spells!, options.MonsterMissiles!, []);
        world.CommitNativeProgressionEntry(new DiabloWorldState.NativeProgressionAdmission(null, floor), prepared.Entry);
        return prepared.Build;
    }
}
