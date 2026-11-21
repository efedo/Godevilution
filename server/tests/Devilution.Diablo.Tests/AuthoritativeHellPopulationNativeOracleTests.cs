using System.Text.Json;
using Xunit;
using Devilution.Engine;
using Devilution.Tests;

namespace Devilution.Diablo.Tests;

/** CI regenerates this corpus from production native code and authored synthetic geometry; no MPQ. */
public sealed class AuthoritativeHellPopulationNativeOracleTests
{
    private const string DirectoryVariable = "GODEVILUTION_HELL_POPULATION_ORACLE_DIRECTORY";

    public static bool HasCorpus => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DirectoryVariable));

    [Fact(SkipUnless = nameof(HasCorpus), Skip = "Generate the archive-free native Hell corpus with the parity script.")]
    [Trait("Category", "Slow")]
    public void HellPhasesAndEveryRawSlotMatchProductionNative()
        => NativeDeepPopulationOracle.Compare(DirectoryVariable,
            "native-hell-population.json", 13, [71, 47, 259, 741281013],
            input => {
                var actual = AuthoritativeHellPopulationGenerator.Generate(HellMetadataTestFixture.PopulationMetadata,
                    input.Depth, input.Seed, 0x13579BDF, NativeDeepPopulationOracle.HeroContext, gameMode: input.Mode);
                return (actual.Initial, actual.Output);
            }, CompareGoldAndShrines);

    private static void CompareGoldAndShrines(NativeDeepPopulationOracle.Case input, JsonElement row)
    {
        var depth = input.Depth;
        var seed = input.Seed;
        var gold = AuthoritativeCathedralThemeItemGenerator.SetupAllItems(new(seed, 0, 2 * depth, 1, false, false),
            HellMetadataTestFixture.PopulationMetadata.Items.Catalog, new(depth,
                GameMode: input.Mode,
                CurrentDungeonLevel: depth), AuthoritativeNativeDungeonFamilyContext.Hell(depth));
        Assert.Equal(row.GetProperty("goldRandomState").GetUInt32(), gold.FinalRandomState);
        Assert.Equal(AuthoritativeCathedralThemeItemNativeOracleTests.ReadItem(row.GetProperty("gold")), gold.Item);
        foreach (var shrine in row.GetProperty("shrines").EnumerateArray()) {
            var rng = new DeterministicLegacyRandom(shrine[0].GetUInt32());
            Assert.Equal(shrine[1].GetInt32(), DiabloWorldCommandProcessor.FindValidShrine(rng,
                input.Mode, 4));
            Assert.Equal(shrine[2].GetUInt32(), rng.State);
        }
    }
}
