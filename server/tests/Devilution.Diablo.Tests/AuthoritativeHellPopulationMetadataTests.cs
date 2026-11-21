using Devilution.Data;
using Devilution.Domain;
using Devilution.Tests;
using Godevilution.Tools;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeHellPopulationMetadataTests
{
    internal static void DetachedHellInputsKeepAllSourceBitsQuadsAndNativeRules()
    {
        var metadata = HellMetadataTestFixture.Metadata;
        Assert.Equal(NativeDungeonFamilies.Hell, metadata.Descriptor);
        Assert.Equal(new[] { 13, 14, 15, 16 }, metadata.DepthRules.Select(r => r.Depth));
        Assert.Equal(137, metadata.Geometry.Pieces.Definitions.Count);
        Assert.Equal(1379, metadata.EffectivePieceProperties.Count);
        Assert.Equal(0x40, metadata.EffectivePieceProperties[0]);
        Assert.Equal(0xBF, metadata.EffectivePieceProperties[1]);
        Assert.Equal(0, metadata.EffectivePieceProperties[210]);
        Assert.All(metadata.EffectivePieceProperties.Skip(456), value => Assert.Equal(0, value));
        Assert.Equal(137, metadata.AutomapSourceWords.Count); Assert.Equal(4, metadata.Palettes.Count);
        Assert.Equal(17, metadata.SourceAssets.Count);
        Assert.Equal(new ushort[] { 2, 2, 6, 0, 6, 6 }, metadata.SetPieces.Get("diab1"));
        Assert.Equal(metadata.Fingerprint, AuthoritativeHellPopulationMetadata.FromProfileSidecar(metadata.ToProfileSidecar()).Fingerprint);
        Assert.Throws<InvalidDataException>(() => metadata.RuleForDepth(12));
        Assert.True(NativeDungeonFamilies.IsAvailable(13));
    }
    internal static void AnyChangedPaletteOrSetDungeonChangesTheDetachedIdentity()
    {
        var first = HellMetadataTestFixture.Metadata;
        Assert.NotEqual(first.Fingerprint, HellMetadataTestFixture.Load(HellMetadataTestFixture.CreateTables(paletteChange: 1)).Fingerprint);
        var pack = first.ToContentPack();
        var table = pack.Tables.Single(t => t.SourcePath == AuthoritativeHellPopulationMetadata.SetPiecesTableName);
        var text = table.ToCanonicalTsv().Replace("diab1.dun\t2\t6", "diab1.dun\t2\t7", StringComparison.Ordinal);
        var changed = new ContentPack(pack.Id, pack.Version, pack.Tables.Select(t => t.SourcePath == table.SourcePath ? TsvTable.Parse(t.SourcePath, text) : t).ToArray(), schema: pack.Schema);
        Assert.Throws<InvalidDataException>(() => AuthoritativeHellPopulationMetadata.Load(changed));
    }
    [Theory]
    [InlineData("diab1.dun\t0\t2", "diab1.dun\t0\t0")]
    [InlineData("diab1.dun\t2\t6", "diab1.dun\t2\t65536")]
    public void CorruptSetDungeonRowsFailClosedAtLoad(string from, string to)
        => CheckCorruptSetDungeonRowsFailClosedAtLoad(from, to);

    internal static void CheckCorruptSetDungeonRowsFailClosedAtLoad(string from, string to)
    {
        var pack = HellMetadataTestFixture.Metadata.ToContentPack();
        var original = pack.Tables.Single(t => t.SourcePath == AuthoritativeHellPopulationMetadata.SetPiecesTableName);
        var text = original.ToCanonicalTsv().Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(original.ToCanonicalTsv(), text);
        var tables = pack.Tables.Select(t => t == original ? TsvTable.Parse(t.SourcePath, text) : t).ToArray();
        Assert.Throws<InvalidDataException>(() => AuthoritativeHellPopulationMetadata.Load(new(pack.Id, pack.Version, tables, schema: pack.Schema)));
    }

    internal static void CompilerPublishesAndReloadsAtomicallyAndRefusesIncompleteInputs()
    {
        var root = Directory.CreateTempSubdirectory("hell-metadata-").FullName;
        try {
            var output = Path.Combine(root, "compiled");
            var receipt = HellPopulationMetadataCompiler.Compile(HellMetadataTestFixture.CreateTables(), output);
            Assert.Equal(HellMetadataTestFixture.Metadata.Fingerprint, receipt.Fingerprint);
            Assert.Equal(receipt.Fingerprint, HellPopulationMetadataCompiler.LoadDirectory(output).Fingerprint);
            Assert.Throws<IOException>(() => HellPopulationMetadataCompiler.Compile(HellMetadataTestFixture.CreateTables(), output));
            File.Delete(Path.Combine(output, AuthoritativeHellPopulationMetadata.SetPiecesTableName));
            Assert.Throws<InvalidDataException>(() => HellPopulationMetadataCompiler.LoadDirectory(output));
        } finally { Directory.Delete(root, true); }
    }
}
