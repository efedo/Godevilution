using System.Text.Json;
using Xunit;
using static Devilution.Diablo.Tests.AuthoritativeCathedralThemeRoomNativeOracleTests;

namespace Devilution.Diablo.Tests;

/** The Caves and Hell captures observe the same production phase owners and raw world slots. */
internal static class NativeDeepPopulationOracle
{
    internal static readonly AuthoritativeCatacombsFreshLevelHeroContext HeroContext = new(11776, 1664, 10, 10, new(30, 31), true);

    internal static void Compare(string directoryVariable, string fileName, int firstDepth, uint[] fixtureSeeds,
        Func<Case, (AuthoritativeNativeInitialPopulationView Initial, AuthoritativeNativeFullPopulationOutput Output)> generate,
        Action<Case, JsonElement> compareFamilyPhases)
    {
        var directory = Environment.GetEnvironmentVariable(directoryVariable)
            ?? throw new InvalidDataException($"Select the generated archive-free population corpus with {directoryVariable}.");
        using var stream = File.OpenRead(Path.Combine(directory, fileName));
        using var document = JsonDocument.Parse(stream);
        var inputs = (from depth in Enumerable.Range(firstDepth, 4)
                      from seed in new[] { 2588U, 1U, 2U, fixtureSeeds[depth - firstDepth] }
                      from mode in new[] { DiabloGameMode.SinglePlayer, DiabloGameMode.Multiplayer }
                      select new Case(depth, seed, mode)).ToArray();
        Assert.Equal(inputs.Length, document.RootElement.GetProperty("caseCount").GetInt32());
        var rows = document.RootElement.GetProperty("cases").EnumerateArray().ToDictionary(ReadCase);
        Assert.Equal(inputs.Select(row => row.Id).Order(StringComparer.Ordinal),
            rows.Keys.Select(row => row.Id).Order(StringComparer.Ordinal));

        NativeDungeonCaseRunner.Run(inputs, input => input.Id, input => {
            var row = rows[input];
            var (initial, output) = generate(input);
            CompareCommonPhases(input.Id, row, initial, output);
            compareFamilyPhases(input, row);
        });
    }

    private static Case ReadCase(JsonElement row)
        => new(row.GetProperty("depth").GetInt32(), row.GetProperty("seed").GetUInt32(),
            row.GetProperty("multiplayer").GetBoolean() ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer);

    private static void CompareCommonPhases(string id, JsonElement row, AuthoritativeNativeInitialPopulationView initial,
        AuthoritativeNativeFullPopulationOutput output)
    {
        Assert.Equal(row.GetProperty("themeRandomState").GetUInt32(), initial.Themes.FinalRandomState);
        Assert.Equal(row.GetProperty("themes").EnumerateArray().Select(t => (t[0].GetInt32(), t[1].GetInt32())),
            initial.Themes.Themes.Select(t => (t.ThemeType, t.RegionId)));
        var objects = ReadWorld(row.GetProperty("afterObjects"));
        Assert.Equal(objects.RandomState, initial.Population.FinalRandomState);
        Assert.Equal(objects.State.ObjectRefs, initial.Population.TileObjectRefs);
        Assert.Equal(objects.State.ObjectSlots, initial.Population.Objects);
        Assert.Equal(objects.State.Pieces, initial.Population.Pieces);
        Assert.Equal(ReadWorld(row.GetProperty("afterMonsters")).RandomState, output.Encounters.FinalRandomState);
        Assert.Equal(ReadWorld(row.GetProperty("afterItems")).RandomState, output.InitialItems.FinalRandomState);
        var themes = output.ThemeRooms;
        EqualWorld(id, ReadWorld(row.GetProperty("expected")),
            new(themes.State, themes.FinalRandomState, themes.FinalThemeOrigin, themes.FinalThemeVar1));
    }

    internal readonly record struct Case(int Depth, uint Seed, DiabloGameMode Mode)
    {
        internal string Id => $"L{Depth}/{Seed}/{Mode}";
    }
}
