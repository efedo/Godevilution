using Devilution.Data;
using Devilution.Domain;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeCavesPopulationMetadataTests
{
    [Fact]
    public void DetachedInputsPreserveNativeGeometrySolFixesAutomapPalettesAndRules()
    {
        var metadata = CavesMetadataTestFixture.Metadata;
        Assert.Equal(156, metadata.Geometry.Pieces.Definitions.Count);
        Assert.Equal(1379, metadata.Geometry.TileProperties.Definitions.Count);
        Assert.Equal(0x40, metadata.EffectivePieceProperties[0]);
        Assert.Equal(AuthoritativeDunTileFlags.None, metadata.Geometry.TileProperties.Definitions[0].Flags);
        Assert.Equal(4, metadata.EffectivePieceProperties[170]);
        Assert.Equal(1, metadata.EffectivePieceProperties[481]);
        Assert.Equal(1, metadata.EffectivePieceProperties[487]);
        Assert.All(metadata.EffectivePieceProperties.Skip(560), value => Assert.Equal(0, value));
        Assert.Equal(Enumerable.Range(0, 156).Select(i => (ushort)(i * 17)), metadata.AutomapSourceWords);
        Assert.Equal(4, metadata.Palettes.Count);
        Assert.All(metadata.Palettes, pair => Assert.Equal(768, pair.Value.Count));
        Assert.Equal(new byte[] { 0, 1, 2 }, metadata.Palettes[AuthoritativeCavesPopulationMetadata.PalettePaths[0]].Take(3));
        Assert.Equal(new[] { 9, 10, 11, 12 }, metadata.DepthRules.Select(r => r.Depth));
        Assert.All(metadata.DepthRules, rule => Assert.Equal((30, 150, 25, 190), (rule.MonsterDensityDivisor,
            rule.MultiplayerMonsterMultiplierPercent, rule.TrapPercent, rule.OrdinaryMonsterCapacity)));
        Assert.Equal(new[] { 251, 254, 257 }, metadata.StoryMessages);
        Assert.Equal(new[] { 1248, 560, 312, 768, 768, 768, 768 }, metadata.SourceAssets.Take(7).Select(r => r.SourceByteCount));
        Assert.Equal(NativeDungeonFamilies.Caves.MetadataSource, AuthoritativeCavesPopulationMetadata.ProfileSidecarPrefix);
        Assert.True(metadata.Descriptor.Available);
        Assert.Equal(12, NativeDungeonFamilies.MaximumAvailableDepth);
        Assert.Throws<InvalidDataException>(() => metadata.RuleForDepth(8));
    }

    [Fact]
    public void TypedPackAndSchemaNeutralProfileRoundTripsAreDetachedAndBound()
    {
        var original = CavesMetadataTestFixture.Metadata;
        var roundTrip = AuthoritativeCavesPopulationMetadata.Load(original.ToContentPack());
        var sidecar = original.ToProfileSidecar();
        Assert.Null(sidecar.Schema);
        var profile = AuthoritativeCavesPopulationMetadata.FromProfileSidecar(sidecar);
        Assert.Equal(original.Fingerprint, roundTrip.Fingerprint);
        Assert.Equal(original.ManifestHash, profile.ManifestHash);
        var empty = new ContentPack("old-profile", "1", [TsvTable.Parse("old.tsv", "id\n1\n")]);
        Assert.Null(AuthoritativeCavesPopulationMetadata.LoadProfileSidecar(new("old", "1", [empty])));
        Assert.Equal(original.Fingerprint, AuthoritativeCavesPopulationMetadata.LoadProfileSidecar(new("profile", "1", [empty, sidecar]))!.Fingerprint);
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesPopulationMetadata.LoadProfileSidecar(new("profile", "1", [sidecar, new ContentPack("conflicting-prefix", sidecar.Version, sidecar.Tables)])));
        Assert.Throws<NotSupportedException>(() => ((IList<byte>)profile.Palettes.Values.First())[0] = 9);
        Assert.NotSame(original.Tables[0], roundTrip.Tables[0]);
    }

    [Theory]
    [InlineData(AuthoritativeCavesPopulationMetadata.DepthTableName, 0, "depth", "8")]
    [InlineData(AuthoritativeCavesPopulationMetadata.DepthTableName, 0, "trap_percent", "20")]
    [InlineData(AuthoritativeCavesPopulationMetadata.DepthTableName, 0, "monster_density_divisor", "0")]
    [InlineData(AuthoritativeCavesPopulationMetadata.DepthTableName, 0, "mp_monster_multiplier_percent", "100")]
    [InlineData(AuthoritativeCavesPopulationMetadata.DepthTableName, 0, "ordinary_monster_capacity", "200")]
    [InlineData(AuthoritativeCavesPopulationMetadata.SourceTableName, 0, "source_path", "levels/l2data/l2.til")]
    [InlineData(AuthoritativeCavesPopulationMetadata.SourceTableName, 0, "source_byte_count", "1648")]
    [InlineData(AuthoritativeCavesPopulationMetadata.SourceTableName, 0, "sha256", "bad")]
    [InlineData(AuthoritativeCavesPopulationMetadata.EffectiveSolTableName, 170, "effective_flags", "0")]
    [InlineData(AuthoritativeCavesPopulationMetadata.SolSourceTableName, 0, "source_flags", "256")]
    [InlineData(AuthoritativeCavesPopulationMetadata.AutomapTableName, 1, "packed_word", "18")]
    [InlineData(AuthoritativeCavesPopulationMetadata.AutomapTableName, 1, "packed_word", "65536")]
    [InlineData(AuthoritativeCavesPopulationMetadata.PalettesTableName, 0, "red", "1")]
    [InlineData(AuthoritativeCavesPopulationMetadata.PalettesTableName, 0, "palette", "other.pal")]
    [InlineData(AuthoritativeCavesPopulationMetadata.StoryTableName, 0, "message_id", "250")]
    public void InvalidProjectedInputsAreRejected(string path, int row, string column, string value)
        => Assert.Throws<InvalidDataException>(() => CavesMetadataTestFixture.Load(CathedralPopulationMetadataCompilerTests.SetCell(
            CavesMetadataTestFixture.Metadata.Tables, path, row, column, value)));

    [Fact]
    public void CompleteCanonicalTableSetAndPackIdentityAreRequired()
    {
        var pack = CavesMetadataTestFixture.Metadata.ToContentPack();
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesPopulationMetadata.Load(new("wrong", pack.Version, pack.Tables, schema: pack.Schema)));
        Assert.Throws<InvalidDataException>(() => CavesMetadataTestFixture.Load(pack.Tables.Skip(1)));
        Assert.Throws<ArgumentException>(() => CavesMetadataTestFixture.Load(pack.Tables.Append(pack.Tables[0])));
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesPopulationMetadata.Load(new(pack.Id, pack.Version, pack.Tables)));
        var sidecar = CavesMetadataTestFixture.Metadata.ToProfileSidecar();
        Assert.Throws<InvalidDataException>(() => AuthoritativeCavesPopulationMetadata.FromProfileSidecar(new(sidecar.Id, sidecar.Version, pack.Tables)));
    }
}
