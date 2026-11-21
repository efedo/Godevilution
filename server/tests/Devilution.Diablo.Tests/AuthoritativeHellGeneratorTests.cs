using System.Buffers.Binary;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeHellGeneratorTests
{
    internal static readonly Lazy<AuthoritativeHellSetPieceCatalog> SetPieces = new(() => new(
        AuthoritativeHellSetPieceCatalog.SourcePaths.ToDictionary(p => p, p => (IReadOnlyList<ushort>)Words(p))));
    internal static ushort[] Words(string name) {
        var bytes = File.ReadAllBytes(Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "test/fixtures", name));
        return Enumerable.Range(0, bytes.Length / 2).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i * 2))).ToArray();
    }
    [Fact]
    public void EveryBundledHellDungeonMatchesNativeTilesTransparencyAndEntries()
    {
        (int Depth, uint Seed, bool Warlord, bool MultiplayerQuests, bool GateOpen, int MainX,
            int MainY, int PreviousX, int PreviousY)[] cases = [
            (13, 428074402U, false, false, false, 26, 64, 49, 77),
            (13, 594689775U, true, false, false, 72, 38, 33, 41),
            (14, 717625719U, false, false, false, 90, 64, 51, 29),
            (14, 815743776U, false, false, false, 66, 60, 27, 75),
            (15, 1583642716U, false, false, false, 44, 26, 88, 67),
            (15, 1583642716U, false, false, true, 44, 26, 88, 67),
            (15, 1256511996U, false, true, false, 80, 70, 34, 65),
            (16, 741281013U, false, false, false, 58, 42, 0, 0),
        ];
        NativeDungeonCaseRunner.Run(cases, row => $"L{row.Depth}/{row.Seed}/warlord={row.Warlord}/multiplayerQuests={row.MultiplayerQuests}/gateOpen={row.GateOpen}",
            row => CompareGolden(row.Depth, row.Seed, row.Warlord, row.MultiplayerQuests, row.GateOpen,
                row.MainX, row.MainY, row.PreviousX, row.PreviousY));
    }

    private static void CompareGolden(int depth, uint seed,
        bool warlord, bool multiplayerQuests, bool gateOpen, int mainX, int mainY, int previousX, int previousY)
    {
        var words = Words($"diablo/{depth}-{seed}{(gateOpen ? "-changed" : "")}.dun");
        var entries = depth == 13 ? new[] { AuthoritativeHellEntry.Main, AuthoritativeHellEntry.Previous, AuthoritativeHellEntry.TownWarpDown }
            : depth == 16 ? [AuthoritativeHellEntry.Main] : new[] { AuthoritativeHellEntry.Main, AuthoritativeHellEntry.Previous };
        foreach (var entry in entries) {
            var actual = AuthoritativeHellGenerator.GenerateFixture(depth, seed, entry, SetPieces.Value, warlord, multiplayerQuests, gateOpen);
            Assert.Equal(words.Skip(2).Take(1600), actual.MegaTiles);
            // Native level_test.hpp calls CreateThemeRooms after generation. Its Hell-only
            // UpdateL4Trans merges nonzero regions when theme rooms exist; the oracle below
            // separately compares the exact pre-population CreateL4Dungeon layer.
            Assert.Equal(words.Skip(20802).Take(6400), Enumerable.Range(0, 6400).Select(i =>
                (ushort)(actual.Themes.Count > 0 && depth != 16 && actual.GetTransparency(16 + i % 80, 16 + i / 80) != 0
                    ? 1 : actual.GetTransparency(16 + i % 80, 16 + i / 80))));
            var point = entry == AuthoritativeHellEntry.Main ? new AuthoritativeCathedralPoint(mainX, mainY)
                : entry == AuthoritativeHellEntry.Previous ? new(previousX, previousY)
                : seed == 428074402 ? new(26, 44) : new(36, 88);
            Assert.Equal(point, actual.EntryPosition);
            Assert.Equal(depth == 16 ? 4 : 0, actual.DiabloQuads.Count);
        }
    }
    [Theory]
    [InlineData(13, 0U)] [InlineData(14, 1U)] [InlineData(15, 2588U)] [InlineData(16, uint.MaxValue)]
    public void RetainedWinningSeedReproducesTilesAndZeroIsAnActualSeed(int depth, uint seed)
    {
        var first = AuthoritativeHellGenerator.Generate(depth, seed, AuthoritativeHellEntry.Main, SetPieces.Value);
        var replay = AuthoritativeHellGenerator.Generate(depth, seed, AuthoritativeHellEntry.Main, SetPieces.Value, first.AttemptSeed);
        Assert.Equal(first.MegaTiles, replay.MegaTiles); Assert.Equal(first.NativeTransparency, replay.NativeTransparency);
        Assert.Equal(first.FinalRandomState, replay.FinalRandomState);
        var zero = AuthoritativeHellGenerator.Generate(depth, 0, AuthoritativeHellEntry.Main, SetPieces.Value);
        var retained = AuthoritativeHellGenerator.Generate(depth, seed, AuthoritativeHellEntry.Main, SetPieces.Value, 0);
        Assert.Equal(zero.MegaTiles, retained.MegaTiles); Assert.Equal(0U, retained.InitialLevelSeed);
        Assert.Throws<NotSupportedException>(() => ((IList<ushort>)first.MegaTiles)[0] = 0);
    }
    [Fact]
    public async Task ConcurrentGenerationsOwnTheirScratchAndPass3ExpandsAllFourNativeQuadrants()
    {
        var tasks = Enumerable.Range(0, 4).Select(i => Task.Run(() => AuthoritativeHellGenerator.Generate(
            13 + i, 2588, AuthoritativeHellEntry.Main, SetPieces.Value), TestContext.Current.CancellationToken)).ToArray();
        await Task.WhenAll(tasks);
        var pieces = new AuthoritativeDunPieceCatalog(Enumerable.Range(0, 137).Select(i => new AuthoritativeDunPieceDefinition((uint)i,
            (uint)i * 4, (uint)i * 4 + 1, (uint)i * 4 + 2, (uint)i * 4 + 3)));
        for (var i = 0; i < tasks.Length; i++) {
            var actual = tasks[i].Result;
            var serial = AuthoritativeHellGenerator.Generate(13 + i, 2588, AuthoritativeHellEntry.Main, SetPieces.Value);
            Assert.Equal(serial.MegaTiles, actual.MegaTiles); Assert.Equal(serial.FinalRandomState, actual.FinalRandomState);
            var fine = AuthoritativeHellPieceMaterializer.Materialize(actual, pieces);
            for (var y = 0; y < 112; y++) for (var x = 0; x < 112; x++) {
                var mega = x is >= 16 and < 96 && y is >= 16 and < 96 ? actual.GetMegaTile((x - 16) / 2, (y - 16) / 2) : 30;
                Assert.Equal((ushort)((mega - 1) * 4 + y % 2 * 2 + x % 2), fine[y * 112 + x]);
            }
        }
        Assert.Throws<InvalidDataException>(() => AuthoritativeHellPieceMaterializer.Materialize(tasks[0].Result, new(pieces.Definitions.Take(136))));
    }

    [Fact]
    public void InvalidInputsFailBeforeGenerationForTheInstalledHellFamily()
    {
        Assert.True(AuthoritativeHellGenerator.Descriptor.Available);
        Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeHellGenerator.Generate(12, 0, AuthoritativeHellEntry.Main));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeHellGenerator.Generate(14, 0, AuthoritativeHellEntry.TownWarpDown));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeHellGenerator.Generate(13, 0, (AuthoritativeHellEntry)99));
        Assert.Throws<InvalidDataException>(() => AuthoritativeHellGenerator.Generate(16, 0, AuthoritativeHellEntry.Main));
    }
}
