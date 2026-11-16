using System.Buffers.Binary;
using Devilution.Tests;
using Godevilution.Tools.Archive;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Pass3 consumes file-sized L3 TIL records; the native level-test helper's 206 zeroed slots are not archive metadata. */
public sealed class AuthoritativeCavesPieceMaterializerTests
{
    public static TheoryData<int, uint, bool> NativeFixtures => new() {
        { 9, 262005438U, false }, { 10, 1630062353U, false }, { 10, 879635115U, true },
        { 11, 384626536U, false }, { 12, 2104541047U, false },
    };

    [Theory]
    [MemberData(nameof(NativeFixtures))]
    public void EveryFixtureMaterializesFrom156LittleEndianTilRecords(int depth, uint seed, bool anvil)
    {
        var til = SyntheticTil();
        AssertFixtureExpansion(depth, seed, anvil, til);
    }

    [Theory(Explicit = true)]
    [MemberData(nameof(NativeFixtures))]
    public void EveryFixtureMaterializesFromThePlayersStockArchive(int depth, uint seed, bool anvil)
    {
        var path = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_SOURCE_ARCHIVE");
        Assert.False(string.IsNullOrWhiteSpace(path), "Set GODEVILUTION_NATIVE_SOURCE_ARCHIVE to the player's DIABDAT.MPQ.");
        using var archive = MpqArchive.Open(path!);
        var til = archive.ReadFile("levels/l3data/l3.til");
        Assert.Equal(1248, til.Length); // 156 native MegaTile records, four uint16_t micro-piece IDs each.
        var pieces = AssertFixtureExpansion(depth, seed, anvil, til);
        // InitL3Triggers consumes these raw, zero-based d-piece IDs; no +1 belongs in TIL expansion.
        Assert.Contains((ushort)170, pieces); Assert.Contains((ushort)167, pieces);
        if (depth == 9) Assert.Contains((ushort)548, pieces);
        Assert.All(pieces, piece => Assert.InRange(piece, (ushort)0, (ushort)559));
    }

    [Theory]
    [InlineData(0)] [InlineData(155)] [InlineData(157)] [InlineData(206)]
    public void WrongOrGappedTilCatalogsAreRejected(int records)
    {
        var result = AuthoritativeCavesGenerator.Generate(9, 262005438, AuthoritativeCavesEntry.Main);
        var definitions = Enumerable.Range(0, records).Select(i => new AuthoritativeDunPieceDefinition((uint)i, 0, 1, 2, 3));
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesPieceMaterializer.Materialize(result, new(definitions)));
        var gap = Enumerable.Range(0, 156).Select(i => new AuthoritativeDunPieceDefinition(i == 155 ? 156U : (uint)i, 0, 1, 2, 3));
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesPieceMaterializer.Materialize(result, new(gap)));
    }

    [Theory]
    [InlineData(0)] [InlineData(157)] [InlineData(206)]
    public void GenerationRejectsMegaTilesOutsideTheNativeTilRange(int invalid)
    {
        var result = AuthoritativeCavesGenerator.Generate(9, 262005438, AuthoritativeCavesEntry.Main);
        var tiles = result.MegaTiles.ToArray(); tiles[0] = (ushort)invalid;
        // Keep the two layers equal so the range guard, rather than their equality guard, must reject them.
        var invalidResult = result with { MegaTiles = tiles, ReplacementMegaTiles = tiles };
        Assert.Throws<InvalidDataException>(invalidResult.Validate);
    }

    [Fact]
    public void SetupGeometryMaterializesWithoutPaddingOrChangingItsMetadata()
    {
        var metadata = CavesMetadataTestFixture.Metadata;
        var result = AuthoritativeCavesGenerator.Generate(9, 262005438, AuthoritativeCavesEntry.Main);
        var fingerprint = metadata.Fingerprint;
        var materialized = AuthoritativeCavesPieceMaterializer.Materialize(result, metadata.Geometry.Pieces);
        Assert.Equal(112 * 112, materialized.Count);
        Assert.Equal(156, metadata.Geometry.Pieces.Definitions.Count);
        Assert.Equal(fingerprint, metadata.Fingerprint);
    }

    [Fact]
    public void AnvilFixtureCannotReferenceAnAbsentL3Record()
    {
        var anvil = Words("levels/l3data/anvil.dun"); anvil[2] = 157;
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesGenerator.GenerateAnvilFixture(879635115, AuthoritativeCavesEntry.Main, anvil));
    }

    private static byte[] SyntheticTil()
    {
        var til = new byte[156 * 8];
        for (var i = 0; i < 156 * 4; i++) BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan(i * 2), (ushort)i);
        return til;
    }

    private static IReadOnlyList<ushort> AssertFixtureExpansion(int depth, uint seed, bool anvil, byte[] til)
    {
        var expectedTiles = Words($"diablo/{depth}-{seed}.dun").Skip(2).Take(1600).ToArray();
        Assert.All(expectedTiles, tile => Assert.InRange(tile, (ushort)1, (ushort)156));
        if (depth == 9) Assert.Contains((ushort)156, expectedTiles); // Warp uses the last real TIL record.
        var result = anvil ? AuthoritativeCavesGenerator.GenerateAnvilFixture(seed, AuthoritativeCavesEntry.Main, Words("levels/l3data/anvil.dun"))
            : AuthoritativeCavesGenerator.Generate(depth, seed, AuthoritativeCavesEntry.Main);
        Assert.Equal(expectedTiles, result.MegaTiles);
        var catalog = AuthoritativeDunPieceCatalog.LoadTil("l3.til", til);
        Assert.Equal(156, catalog.Definitions.Count);
        var actual = AuthoritativeCavesPieceMaterializer.Materialize(result, catalog);
        Assert.Equal(112 * 112, actual.Count);
        // Independent raw-byte expansion of the fixture's coarse layer, not of the generated result/catalog.
        // Native DRLG_LPass3(8 - 1) fills the exterior with record 7, then overlays the 80x80 interior at (16,16).
        for (var y = 0; y < 112; y++)
            for (var x = 0; x < 112; x++) {
                var tile = x is >= 16 and < 96 && y is >= 16 and < 96
                    ? expectedTiles[(y - 16) / 2 * 40 + (x - 16) / 2] : 8;
                var offset = (tile - 1) * 8 + ((y & 1) * 2 + (x & 1)) * 2;
                Assert.Equal(BinaryPrimitives.ReadUInt16LittleEndian(til.AsSpan(offset)), actual[y * 112 + x]);
            }
        Assert.Throws<NotSupportedException>(() => ((IList<ushort>)actual)[0] = 1);
        return actual;
    }

    private static ushort[] Words(string relative)
    {
        var bytes = File.ReadAllBytes(Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "test/fixtures", relative));
        return Enumerable.Range(0, bytes.Length / 2).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i * 2))).ToArray();
    }
}
