using System.Buffers.Binary;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeCavesGeneratorTests
{
    [Fact]
    public void EveryBundledNativeCavesFixtureMatchesAllMegaTilesTransparencyAndEntryPoints()
    {
        (int Depth, uint Seed, int MainX, int MainY,
            int PreviousX, int PreviousY, bool Anvil)[] cases = [
            (9, 262005438U, 41, 73, 73, 59, false),
            (10, 1630062353U, 55, 37, 19, 47, false),
            (10, 879635115U, 75, 41, 27, 45, true),
            (11, 384626536U, 29, 19, 65, 65, false),
            (12, 2104541047U, 35, 23, 21, 83, false),
        ];
        NativeDungeonCaseRunner.Run(cases, row => $"L{row.Depth}/{row.Seed}/anvil={row.Anvil}",
            row => CompareGolden(row.Depth, row.Seed, row.MainX, row.MainY, row.PreviousX, row.PreviousY,
                row.Anvil));
    }

    private static void CompareGolden(int depth, uint seed,
        int mainX, int mainY, int previousX, int previousY, bool anvil)
    {
        var words = Words(Path.Combine("diablo", $"{depth}-{seed}.dun"));
        Assert.Equal(new ushort[] { 40, 40 }, words.Take(2));
        var entries = depth == 9 ? new[] { AuthoritativeCavesEntry.Main, AuthoritativeCavesEntry.Previous, AuthoritativeCavesEntry.TownWarpDown }
            : new[] { AuthoritativeCavesEntry.Main, AuthoritativeCavesEntry.Previous };
        AuthoritativeCavesGenerationResult? baseline = null;
        foreach (var entry in entries) {
            // level_l3_test.cpp explicitly enables Anvil only for 10-879635115. Runtime Generate never enables it.
            var actual = anvil ? AuthoritativeCavesGenerator.GenerateAnvilFixture(seed, entry, Words("levels/l3data/anvil.dun"))
                : AuthoritativeCavesGenerator.Generate(depth, seed, entry);
            Assert.Equal(words.Skip(2).Take(1600), actual.MegaTiles);
            Assert.Equal(words.Skip(20802).Take(6400), Enumerable.Range(0, 6400)
                .Select(i => (ushort)actual.GetTransparency(16 + i % 80, 16 + i / 80)));
            var expected = entry == AuthoritativeCavesEntry.Main ? new AuthoritativeCathedralPoint(mainX, mainY)
                : entry == AuthoritativeCavesEntry.Previous ? new(previousX, previousY) : new(37, 35);
            Assert.Equal(expected, actual.EntryPosition);
            Assert.Equal(actual.MegaTiles, actual.ReplacementMegaTiles);
            Assert.Equal(new AuthoritativeCathedralPoint(16, 16), actual.MinimumBounds);
            Assert.Equal(new AuthoritativeCathedralPoint(96, 96), actual.MaximumBounds);
            Assert.Equal(default, actual.SetPieceRoom);
            Assert.Equal(anvil, actual.AnvilAvailable);
            Assert.Equal(actual.Themes.Count + 1, actual.NextTransparencyValue);
            if (!anvil) {
                Assert.Equal(default, actual.SetPiece);
                Assert.All(actual.ProtectedMegaTiles, Assert.False);
                Assert.All(actual.NativeTileFlags, flag => Assert.Equal(0, flag));
            } else {
                Assert.Equal(121, actual.ProtectedMegaTiles.Count(v => v));
                Assert.Equal(484, actual.NativeTileFlags.Count(v => v == 8));
            }
            if (baseline is not null) {
                Assert.Equal(baseline.MegaTiles, actual.MegaTiles);
                Assert.Equal(baseline.NativeTransparency, actual.NativeTransparency);
                Assert.Equal(baseline.ProtectedMegaTiles, actual.ProtectedMegaTiles);
                Assert.Equal(baseline.Themes, actual.Themes);
                Assert.Equal(baseline.FinalRandomState, actual.FinalRandomState);
                Assert.Equal(baseline.AttemptSeed, actual.AttemptSeed);
            }
            baseline = actual;
        }
    }

    [Fact]
    public void PublicProfileAlwaysDisablesAnvilIncludingTheQuestEnabledFixtureSeed()
    {
        var actual = AuthoritativeCavesGenerator.Generate(10, 879635115, AuthoritativeCavesEntry.Main);
        Assert.False(actual.AnvilAvailable); Assert.Equal(default, actual.SetPiece);
        Assert.All(actual.ProtectedMegaTiles, Assert.False);
        Assert.False(Words("diablo/10-879635115.dun").Skip(2).Take(1600).SequenceEqual(actual.MegaTiles));
    }

    [Theory]
    [InlineData(9, 0U)] [InlineData(9, 1U)] [InlineData(10, 2588U)]
    [InlineData(11, 0x80000000U)] [InlineData(12, uint.MaxValue)]
    public void RetainedZeroAndWinningAttemptReplayHaveIndependentImmutableNativeState(int depth, uint seed)
    {
        var first = AuthoritativeCavesGenerator.Generate(depth, seed, AuthoritativeCavesEntry.Main);
        var replay = AuthoritativeCavesGenerator.Generate(depth, first.AttemptSeed, AuthoritativeCavesEntry.Main);
        Assert.Equal(first.MegaTiles, replay.MegaTiles); Assert.Equal(first.NativeTransparency, replay.NativeTransparency);
        Assert.Equal(first.FinalRandomState, replay.FinalRandomState); Assert.Equal(first.Themes, replay.Themes);
        var zero = AuthoritativeCavesGenerator.Generate(depth, 0, AuthoritativeCavesEntry.Main);
        var retained = AuthoritativeCavesGenerator.Generate(depth, seed, AuthoritativeCavesEntry.Main, retainedLevelSeed: 0);
        Assert.Equal(0U, retained.InitialLevelSeed); Assert.Null(zero.InitialLevelSeed);
        Assert.Equal(zero.MegaTiles, retained.MegaTiles); Assert.Equal(zero.FinalRandomState, retained.FinalRandomState);
        var owned = first.MegaTiles.ToArray();
        _ = AuthoritativeCavesGenerator.Generate(9, seed ^ 0xABCDEF01, AuthoritativeCavesEntry.Previous);
        Assert.Equal(owned, first.MegaTiles);
        Assert.Throws<NotSupportedException>(() => ((IList<ushort>)first.MegaTiles)[0] = 7);
        Assert.Throws<ArgumentOutOfRangeException>(() => first.GetMegaTile(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.GetTransparency(112, 0));
        Assert.Contains(first.MegaTiles, v => v is >= 25 and <= 45);
    }

    [Fact]
    public async Task ConcurrentGenerationsDoNotShareTheNativeRngOrScratchGrids()
    {
        var a = AuthoritativeCavesGenerator.Generate(9, 262005438, AuthoritativeCavesEntry.Main);
        var b = AuthoritativeCavesGenerator.Generate(12, 2104541047, AuthoritativeCavesEntry.Previous);
        var tasks = Enumerable.Range(0, 4).Select(i => Task.Run(() => AuthoritativeCavesGenerator.Generate(
            i % 2 == 0 ? a.Depth : b.Depth, i % 2 == 0 ? a.InputSeed : b.InputSeed, i % 2 == 0 ? a.Entry : b.Entry), TestContext.Current.CancellationToken)).ToArray();
        await Task.WhenAll(tasks);
        for (var i = 0; i < tasks.Length; i++) {
            Assert.Equal(i % 2 == 0 ? a.MegaTiles : b.MegaTiles, tasks[i].Result.MegaTiles);
            Assert.Equal(i % 2 == 0 ? a.FinalRandomState : b.FinalRandomState, tasks[i].Result.FinalRandomState);
        }
    }

    [Fact]
    public void UnsupportedDepthEntryPolicyAndMalformedFixtureInputsFailBeforeGeneration()
    {
        foreach (var depth in new[] { -1, 0, 5, 8, 13, 17, int.MaxValue })
            Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeCavesGenerator.Generate(depth, 0, AuthoritativeCavesEntry.Main));
        foreach (var depth in new[] { 10, 11, 12 })
            Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeCavesGenerator.Generate(depth, 0, AuthoritativeCavesEntry.TownWarpDown));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeCavesGenerator.Generate(9, 0, (AuthoritativeCavesEntry)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeCavesGenerator.Generate(9, 0, AuthoritativeCavesEntry.Main,
            policy: (AuthoritativeCavesGenerationPolicy)99));
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesGenerator.GenerateAnvilFixture(0, AuthoritativeCavesEntry.Main, []));
    }

    [Fact]
    public void Pass3UsesSuppliedTilPiecesAndNativeEightExteriorWithoutAnArchive()
    {
        var result = AuthoritativeCavesGenerator.Generate(9, 262005438, AuthoritativeCavesEntry.Main);
        var definitions = Enumerable.Range(0, 156).Select(i => new AuthoritativeDunPieceDefinition((uint)i,
            (uint)i * 4, (uint)i * 4 + 1, (uint)i * 4 + 2, (uint)i * 4 + 3)).ToArray();
        var pieces = AuthoritativeCavesPieceMaterializer.Materialize(result, new(definitions));
        Assert.Equal(112 * 112, pieces.Count);
        for (var y = 0; y < 112; y++)
            for (var x = 0; x < 112; x++) {
                var mega = x is >= 16 and < 96 && y is >= 16 and < 96 ? result.GetMegaTile((x - 16) / 2, (y - 16) / 2) : 8;
                Assert.Equal((ushort)((mega - 1) * 4 + y % 2 * 2 + x % 2), pieces[y * 112 + x]);
            }
        Assert.Throws<NotSupportedException>(() => ((IList<ushort>)pieces)[0] = 1);
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesPieceMaterializer.Materialize(result, new(definitions.Take(155))));
    }

    private static ushort[] Words(string relative)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
        Assert.NotNull(root);
        var bytes = File.ReadAllBytes(Path.Combine(root.FullName, "test", "fixtures", relative));
        Assert.True(bytes.Length % 2 == 0);
        return Enumerable.Range(0, bytes.Length / 2).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i * 2, 2))).ToArray();
    }
}
