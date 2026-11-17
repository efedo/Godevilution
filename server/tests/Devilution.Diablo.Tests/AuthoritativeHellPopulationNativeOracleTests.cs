using System.Text.Json;
using Xunit;
using Devilution.Engine;
using Devilution.Tests;
using static Devilution.Diablo.Tests.AuthoritativeCathedralThemeRoomNativeOracleTests;

namespace Devilution.Diablo.Tests;

/** CI regenerates this corpus from production native code and authored synthetic geometry; no MPQ. */
public sealed class AuthoritativeHellPopulationNativeOracleTests
{
    private static readonly AuthoritativeSpellCatalog Spells = AuthoritativeSpellCatalog.LoadTsv("spells.tsv",
        File.ReadAllText(Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "server/content/base/spells.tsv")));
    public static TheoryData<int, uint, bool> Cases {
        get {
            var rows = new TheoryData<int, uint, bool>();
            var fixtures = new uint[] { 71, 47, 259, 741281013 };
            for (var depth = 13; depth <= 16; depth++) foreach (var seed in new[] { 2588U, 1U, 2U, fixtures[depth - 13] })
                foreach (var mp in new[] { false, true }) rows.Add(depth, seed, mp);
            return rows;
        }
    }
    private static readonly Lazy<JsonElement> Corpus = new(() => {
        var directory = Environment.GetEnvironmentVariable("GODEVILUTION_HELL_POPULATION_ORACLE_DIRECTORY")
            ?? throw new InvalidDataException("Select the generated archive-free Hell population corpus.");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "native-hell-population.json")));
        Assert.Equal(32, doc.RootElement.GetProperty("caseCount").GetInt32());
        return doc.RootElement.Clone();
    });

    public static bool HasCorpus => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GODEVILUTION_HELL_POPULATION_ORACLE_DIRECTORY"));

    [Theory(SkipUnless = nameof(HasCorpus), Skip = "Generate the archive-free native Hell corpus with the parity script.")] [MemberData(nameof(Cases))] [Trait("Category", "Slow")]
    public void HellPhasesAndEveryRawSlotMatchProductionNative(int depth, uint seed, bool multiplayer)
    {
        var row = Corpus.Value.GetProperty("cases").EnumerateArray().Single(r =>
            r.GetProperty("depth").GetInt32() == depth && r.GetProperty("seed").GetUInt32() == seed
                && r.GetProperty("multiplayer").GetBoolean() == multiplayer);
        var actual = AuthoritativeHellPopulationGenerator.Generate(HellMetadataTestFixture.PopulationMetadata,
            depth, seed, 0x13579BDF, new(11776, 1664, 10, 10, new(30, 31), true),
            gameMode: multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer);
        Assert.Equal(row.GetProperty("themeRandomState").GetUInt32(), actual.Themes.FinalRandomState);
        Assert.Equal(row.GetProperty("themes").EnumerateArray().Select(t => (t[0].GetInt32(), t[1].GetInt32())),
            actual.Themes.Themes.Select(t => (t.ThemeType, t.RegionId)));
        var objects = ReadWorld(row.GetProperty("afterObjects"));
        Assert.Equal(objects.RandomState, actual.Objects.FinalRandomState);
        Assert.Equal(objects.State.ObjectRefs, actual.Objects.TileObjectRefs);
        Assert.Equal(objects.State.ObjectSlots, actual.Objects.Objects);
        Assert.Equal(objects.State.Pieces, actual.Objects.Pieces);
        Assert.Equal(ReadWorld(row.GetProperty("afterMonsters")).RandomState, actual.Encounters.FinalRandomState);
        Assert.Equal(ReadWorld(row.GetProperty("afterItems")).RandomState, actual.InitialItems.FinalRandomState);
        EqualWorld($"L{depth}/{seed}/mp={multiplayer}", ReadWorld(row.GetProperty("expected")),
            new(actual.State, actual.FinalRandomState, actual.ThemeRooms.FinalThemeOrigin, actual.ThemeRooms.FinalThemeVar1));
        var gold = AuthoritativeCathedralThemeItemGenerator.SetupAllItems(new(seed, 0, 2 * depth, 1, false, false),
            HellMetadataTestFixture.PopulationMetadata.Items.Catalog, new(depth,
                GameMode: multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer,
                CurrentDungeonLevel: depth), AuthoritativeNativeDungeonFamilyContext.Hell(depth));
        Assert.Equal(row.GetProperty("goldRandomState").GetUInt32(), gold.FinalRandomState);
        Assert.Equal(AuthoritativeCathedralThemeItemNativeOracleTests.ReadItem(row.GetProperty("gold")), gold.Item);
        foreach (var shrine in row.GetProperty("shrines").EnumerateArray()) {
            var rng = new DeterministicLegacyRandom(shrine[0].GetUInt32());
            Assert.Equal(shrine[1].GetInt32(), DiabloWorldCommandProcessor.FindValidShrine(rng,
                multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer, 4));
            Assert.Equal(shrine[2].GetUInt32(), rng.State);
        }
    }
}
