using System.Text.Json;
using Xunit;
using Devilution.Engine;
using Devilution.Tests;

namespace Devilution.Diablo.Tests;

/** CI regenerates this corpus from production native code and authored synthetic geometry; no MPQ. */
public sealed class AuthoritativeCavesPopulationNativeOracleTests
{
    private static readonly AuthoritativeSpellCatalog Spells = AuthoritativeSpellCatalog.LoadTsv("spells.tsv",
        File.ReadAllText(Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "server/content/base/spells.tsv")));

    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public void CavesPhasesAndEveryRawSlotMatchProductionNative()
        => NativeDeepPopulationOracle.Compare("GODEVILUTION_CAVES_POPULATION_ORACLE_DIRECTORY",
            "native-caves-population.json", 9, [262005438, 1630062353, 384626536, 2104541047],
            input => {
                var actual = AuthoritativeCavesPopulationGenerator.Generate(AuthoritativeCavesPopulationTests.Metadata,
                    input.Depth, input.Seed, 0x13579BDF, NativeDeepPopulationOracle.HeroContext, gameMode: input.Mode);
                return (actual.Initial, actual.Output);
            }, CompareNova);

    private static void CompareNova(NativeDeepPopulationOracle.Case input, JsonElement row)
    {
        var depth = input.Depth;
        var seed = input.Seed;
        var nova = row.GetProperty("nova");
        var random = new DeterministicLegacyRandom(seed);
        var controller = DiabloCombatCommandProcessor.AddObjectTrapMissile(10, 11, 11, (uint)depth, 3,
            50, 50, 51, 51, 0, 42, true, random, depth);
        Assert.Equal(nova.GetProperty("createdRandomState").GetUInt32(), random.State);
        Assert.Equal(nova.GetProperty("damage").GetInt32(), controller.Damage);
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112);
        world.Projectiles.Add(controller.EntityId, controller);
        var processor = new DiabloCombatCommandProcessor(world, Spells, new(10, 1, 100), random);
        processor.ProcessTrapNova(controller);
        Assert.Equal(nova.GetProperty("processedRandomState").GetUInt32(), random.State);
        Assert.Equal(36, world.Projectiles.Count);
        Assert.Equal(nova.GetProperty("balls").EnumerateArray().Select(b => string.Join(",", b.EnumerateArray().Select(v => v.GetInt32()))),
            world.Projectiles.Values.Select(b => $"{b.VelocityX},{b.VelocityY},{b.NativePresentationInitialFrame},{b.RemainingTicks}"));
    }
}
