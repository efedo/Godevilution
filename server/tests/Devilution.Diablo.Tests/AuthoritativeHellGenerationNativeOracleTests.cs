using System.Text.Json;
using Xunit;

namespace Devilution.Diablo.Tests;

/** CI regenerates the corpus using production CreateL4Dungeon and only bundled DUN fixtures. */
public sealed class AuthoritativeHellGenerationNativeOracleTests
{
    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public void EveryNativeLayerEntryRngStateAndDrawCountMatchesAcrossAllSeededCases()
    {
        var directory = Environment.GetEnvironmentVariable("GODEVILUTION_HELL_GENERATION_ORACLE_DIRECTORY")
            ?? throw new InvalidDataException("Select the generated archive-free Hell generation corpus.");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "native-hell-generation.json")));
        Assert.Equal(96, doc.RootElement.GetProperty("caseCount").GetInt32());
        var pieces = new AuthoritativeDunPieceCatalog(Enumerable.Range(0, 137).Select(i => new AuthoritativeDunPieceDefinition((uint)i,
            (uint)i * 4, (uint)i * 4 + 1, (uint)i * 4 + 2, (uint)i * 4 + 3)));
        var cases = doc.RootElement.GetProperty("cases");
        Assert.Equal(96, cases.GetArrayLength());
        NativeDungeonCaseRunner.Run(cases.EnumerateArray(), CaseId, row => CompareGeneration(row, pieces));
    }

    private static string CaseId(JsonElement row)
        => $"L{row.GetProperty("depth").GetInt32()}/{row.GetProperty("seed").GetUInt32()}/"
            + $"{(AuthoritativeHellEntry)row.GetProperty("entry").GetInt32()}/retainedZero={row.GetProperty("retainedZero").GetInt32()}";

    private static void CompareGeneration(JsonElement row, AuthoritativeDunPieceCatalog pieces)
    {
        var actual = AuthoritativeHellGenerator.Generate(row.GetProperty("depth").GetInt32(), row.GetProperty("seed").GetUInt32(),
            (AuthoritativeHellEntry)row.GetProperty("entry").GetInt32(), AuthoritativeHellGeneratorTests.SetPieces.Value,
            row.GetProperty("retainedZero").GetInt32() == 1 ? 0U : null);
        Assert.Equal(row.GetProperty("attemptSeed").GetUInt32(), actual.AttemptSeed);
        Assert.Equal(row.GetProperty("randomState").GetUInt32(), actual.FinalRandomState);
        Assert.Equal(row.GetProperty("drawCount").GetInt32(), actual.RandomDrawCount);
        Assert.Equal(row.GetProperty("entryPosition").EnumerateArray().Select(v => v.GetInt32()), new[] { actual.EntryPosition.X, actual.EntryPosition.Y });
        Equal("megaTiles", actual.MegaTiles.Select(v => (int)v)); Equal("replacementTiles", actual.ReplacementMegaTiles.Select(v => (int)v));
        Equal("protected", actual.ProtectedMegaTiles.Select(v => v ? 1 : 0)); Equal("transparency", actual.NativeTransparency.Select(v => (int)v));
        Equal("flags", actual.NativeTileFlags.Select(v => (int)v)); Equal("pieces", AuthoritativeHellPieceMaterializer.Materialize(actual, pieces).Select(v => (int)v));
        Assert.Equal(row.GetProperty("nextTransparency").GetInt32(), actual.NextTransparencyValue);
        Assert.Equal(row.GetProperty("themes").EnumerateArray().Select(t => string.Join(",", t.EnumerateArray().Select(v => v.GetInt32()))),
            actual.Themes.Select(t => $"{t.X},{t.Y},{t.Width},{t.Height},{t.Transparency}"));
        void Equal(string name, IEnumerable<int> values) => Assert.Equal(row.GetProperty(name).EnumerateArray().Select(v => v.GetInt32()), values);
    }
}
