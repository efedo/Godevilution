using System.Text.Json;
using Xunit;
using Devilution.Engine;
using Devilution.Tests;
using static Devilution.Diablo.Tests.AuthoritativeCathedralThemeRoomNativeOracleTests;

namespace Devilution.Diablo.Tests;

/** CI regenerates this corpus from production native code and authored synthetic geometry; no MPQ. */
public sealed class AuthoritativeCavesPopulationNativeOracleTests
{
    private static readonly AuthoritativeSpellCatalog Spells = AuthoritativeSpellCatalog.LoadTsv("spells.tsv",
        File.ReadAllText(Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "server/content/base/spells.tsv")));
    public static TheoryData<int, uint, bool> Cases {
        get {
            var rows = new TheoryData<int, uint, bool>();
            var fixtures = new uint[] { 262005438, 1630062353, 384626536, 2104541047 };
            for (var depth = 9; depth <= 12; depth++) foreach (var seed in new[] { 2588U, 1U, 2U, fixtures[depth - 9] })
                foreach (var mp in new[] { false, true }) rows.Add(depth, seed, mp);
            return rows;
        }
    }
    private static readonly Lazy<JsonElement> Corpus = new(() => {
        var directory = Environment.GetEnvironmentVariable("GODEVILUTION_CAVES_POPULATION_ORACLE_DIRECTORY")
            ?? throw new InvalidDataException("Select the generated archive-free Caves population corpus.");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "native-caves-population.json")));
        Assert.Equal(32, doc.RootElement.GetProperty("caseCount").GetInt32());
        return doc.RootElement.Clone();
    });

    [Theory(Explicit = true)] [MemberData(nameof(Cases))] [Trait("Category", "Slow")]
    public void CavesPhasesAndEveryRawSlotMatchProductionNative(int depth, uint seed, bool multiplayer)
    {
        var row = Corpus.Value.GetProperty("cases").EnumerateArray().Single(r =>
            r.GetProperty("depth").GetInt32() == depth && r.GetProperty("seed").GetUInt32() == seed
                && r.GetProperty("multiplayer").GetBoolean() == multiplayer);
        var actual = AuthoritativeCavesPopulationGenerator.Generate(AuthoritativeCavesPopulationTests.Metadata,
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
