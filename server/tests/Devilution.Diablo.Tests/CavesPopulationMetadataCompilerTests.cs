using System.Reflection;
using Devilution.Data;
using Devilution.Tests;
using Godevilution.Tools;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class CavesPopulationMetadataCompilerTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("caves-metadata-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    [Trait("Category", "Slow")]
    public void PublicationIsDeterministicReloadableCrLfAndRefusesReplacement()
    {
        var tables = CavesMetadataTestFixture.Metadata.Tables;
        var first = CavesPopulationMetadataCompiler.Compile(tables, Path.Combine(root, "one"));
        var second = CavesPopulationMetadataCompiler.Compile(tables.Reverse(), Path.Combine(root, "two"));
        Assert.Equal((first.Fingerprint, first.ManifestHash, first.FileTreeHash), (second.Fingerprint, second.ManifestHash, second.FileTreeHash));
        Assert.Equal(AuthoritativeCavesPopulationMetadata.TableNames.Count, first.TableCount);
        Assert.Equal(first.Fingerprint, CavesPopulationMetadataCompiler.LoadDirectory(first.OutputDirectory).Fingerprint);
        foreach (var file in Directory.EnumerateFiles(first.OutputDirectory))
            Assert.DoesNotContain("\n", File.ReadAllText(file).Replace("\r\n", "", StringComparison.Ordinal));
        Assert.Throws<IOException>(() => CavesPopulationMetadataCompiler.Compile(tables, first.OutputDirectory));
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void DirectoryAndCliUseTheSameClosedInputContractAndNeverPartiallyPublish()
    {
        var input = Path.Combine(root, "input"); Directory.CreateDirectory(input);
        foreach (var table in CavesMetadataTestFixture.Metadata.Tables)
            File.WriteAllText(Path.Combine(input, table.SourcePath), table.ToCanonicalTsv());
        var output = Path.Combine(root, "output");
        Assert.Throws<InvalidDataException>(() => CavesPopulationMetadataCompiler.CompileDirectory(input, Path.Combine(input, "child")));
        File.WriteAllText(Path.Combine(input, "unexpected.tsv"), "id\n1\n");
        Assert.Throws<InvalidDataException>(() => CavesPopulationMetadataCompiler.CompileDirectory(input, output));
        Assert.False(Directory.Exists(output)); File.Delete(Path.Combine(input, "unexpected.tsv"));
        var program = typeof(CavesPopulationMetadataCompiler).Assembly.GetType("Godevilution.Tools.Program")!;
        var main = program.GetMethod("Main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        int Run(params string[] args) => (int)main.Invoke(null, [args])!;
        Assert.Equal(1, Run("--compile-caves-population-metadata", "--compile-catacombs-population-metadata", "--metadata-directory", input, "--output-directory", output));
        Assert.False(Directory.Exists(output));
        Assert.Equal(0, Run("--compile-caves-population-metadata", "--metadata-directory", input, "--output-directory", output));
        Assert.Equal(CavesMetadataTestFixture.Metadata.Fingerprint, CavesPopulationMetadataCompiler.LoadDirectory(output).Fingerprint);
        File.Delete(Path.Combine(input, AuthoritativeCavesPopulationMetadata.AutomapTableName));
        Assert.Throws<InvalidDataException>(() => CavesPopulationMetadataCompiler.CompileDirectory(input, Path.Combine(root, "missing")));
        Assert.Empty(Directory.EnumerateDirectories(root, "*.caves-staging-*"));
    }

    [Fact]
    public void ChangedArchivePaletteChangesTheCompiledAndProfileIdentity()
    {
        var changed = CavesMetadataTestFixture.Load(CavesMetadataTestFixture.CreateTables(paletteChange: 1));
        Assert.NotEqual(CavesMetadataTestFixture.Metadata.Fingerprint, changed.Fingerprint);
        Assert.NotEqual(CavesMetadataTestFixture.Metadata.ManifestHash, changed.ManifestHash);
        Assert.NotEqual(new ContentManifest("profile", "1", [CavesMetadataTestFixture.Metadata.ToProfileSidecar()]).Sha256,
            new ContentManifest("profile", "1", [changed.ToProfileSidecar()]).Sha256);
    }
}
