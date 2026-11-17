using Devilution.Data;
using Devilution.Diablo;
using Devilution.Engine;

namespace Devilution.Tests;

/** Real shared-family owner and native raw pools, using only public tables and authored geometry. */
internal sealed class HellPopulationTestFixture
{
    private static readonly Lazy<DiabloContentActivation> Content = new(() => {
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "server/content/base"));
        return DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack])));
    });
    private static readonly Lazy<NativeShrineTestFixture.ProductionItemContent> ItemContent = new(() => NativeShrineTestFixture.CreateProductionItemContent(true));
    internal AuthoritativeNativeDungeonFloorBuild Build { get; }
    internal DiabloSimulation Simulation { get; }
    internal DiabloWorldState World => Simulation.WorldState;
    internal DiabloWorldCommandProcessor Rules { get; }
    internal DiabloCombatCommandProcessor Combat { get; }
    internal AuthoritativePlayerState Player { get; }
    internal AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> Runtime { get; }
    internal DiabloPlayerTemplate Template { get; }
    internal AuthoritativeSpellCatalog Spells => Content.Value.Simulation.Spells!;
    internal AuthoritativeItemCatalog Items => ItemContent.Value.Items;
    internal HellPopulationTestFixture(int depth, uint seed = 2588, DiabloCathedralItemCheckpoint? savedItems = null)
    {
        var activation = Content.Value;
        Template = activation.PlayerLoadouts.CreateTemplate("hell-test", 0, null, null, null, (uint)depth, 57, 40);
        var startTable = TsvTable.Parse(AuthoritativeCathedralNativeCharacterStart.TableName,
            "class_id\tclass_symbol\thero_base_life_maximum\thero_base_mana_maximum\thero_light_radius\thero_idle_frames\n"
            + $"0\twarrior\t{Template.BaseLifeMaximum}\t{Template.BaseManaMaximum}\t{Template.CreatePlayer().LightRadius}\t10\n");
        var character = AuthoritativeCathedralNativeCharacterStart.Resolve(startTable, activation.PlayerClasses,
            activation.PlayerAnimations, activation.PlayerLoadouts);
        var runtime = AuthoritativeCathedralMonsterRuntimeCatalog.LoadTable(TsvTable.Parse(AuthoritativeCathedralMonsterRuntimeCatalog.TableName,
            File.ReadAllText(Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "test/fixtures/native-open-metadata", AuthoritativeCathedralMonsterRuntimeCatalog.TableName))));
        var pipeline = AuthoritativeHellNativePopulationBuilder.CreatePipeline(HellMetadataTestFixture.PopulationMetadata,
            seed, 0x13579BDF, character, runtime, activation.PlayerClasses, activation.TrustedOptions!.MonsterTypes!, Items,
            Spells, [], ItemContent.Value.Sidecars);
        var hero = character.Hero;
        Build = pipeline.Build(new((uint)depth, hero, [], new('A', 64)) { CurrentLifeQ6 = hero.MaximumLifeBase });
        var world = DiabloWorldState.CreateNativeDungeonFloor(Build, Items, Spells, activation.MonsterMissiles!, savedItems: savedItems);
        var random = new DeterministicLegacyRandom(1234);
        var combatRules = new AuthoritativeCombatRules(10, 1, 100);
        var stores = new StoreCatalog();
        Rules = new(world, random: random, items: Items, spells: Spells, spellBooks: activation.Simulation.SpellBooks);
        Combat = new(world, Spells, combatRules, random, monsterMissiles: activation.MonsterMissiles);
        Simulation = new(stores, world, new(stores, DiabloModule.Instance.Rules, combatRules, random, spells: Spells, items: Items),
            Rules, Combat, Spells, random, combatRules, activation.PlayerClasses, activation.PlayerAnimations,
            items: Items, monsterTypes: activation.TrustedOptions.MonsterTypes, monsterMissiles: activation.MonsterMissiles,
            spellBooks: activation.Simulation.SpellBooks);
        Simulation.ConfigureNativeMonsterMetadata(Build.Monsters.SharedRuntime.MetadataFingerprint);
        var start = Enumerable.Range(0, 112 * 112).First(c => world.IsWalkable((uint)depth, c % 112, c / 112)
            && !world.IsOccupied((uint)depth, c % 112, c / 112, [], 0));
        Template = new(0, 0, Template.Life, Template.Mana, Template.ManaMaximum,
            Template.Attributes, [], Enumerable.Repeat(-1, 40).ToArray(), [], start % 112, start / 112,
            Template.LifeMaximum, 1, (uint)depth, 0, baseLifeMaximum: Template.BaseLifeMaximum,
            baseManaMaximum: Template.BaseManaMaximum, playerClass: activation.PlayerClasses.GetRequired(0), items: Items);
        Runtime = Simulation.CreateRuntime(Template);
        Runtime.Write("hell-test", p => p.EntityId = 0x70000001);
        Player = Runtime.Read("hell-test", p => p);
        Player.LevelId = (uint)depth;
    }
}
