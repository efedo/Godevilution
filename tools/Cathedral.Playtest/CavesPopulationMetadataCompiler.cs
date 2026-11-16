using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Devilution.Data;
using Devilution.Diablo;

namespace Godevilution.Tools;

public sealed record CavesPopulationMetadataCompilation(string OutputDirectory, string Fingerprint, string ManifestHash, string FileTreeHash, int TableCount);

/** Offline compiler for the complete detached Caves pack. No archive or installation discovery occurs on this path. */
public static class CavesPopulationMetadataCompiler
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public static CavesPopulationMetadataCompilation CompileDirectory(string inputDirectory, string outputDirectory)
    {
        var input = Path.GetFullPath(inputDirectory); var output = Path.GetFullPath(outputDirectory);
        if (input.Equals(output, StringComparison.OrdinalIgnoreCase) || output.StartsWith(input.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || input.StartsWith(output.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Caves metadata input and output directories must not overlap.");
        RequireFiles(input, manifest: false);
        return Compile(AuthoritativeCavesPopulationMetadata.TableNames.Select(n => TsvTable.Parse(n, File.ReadAllText(Path.Combine(input, n), Utf8))), output);
    }
    public static CavesPopulationMetadataCompilation Compile(IEnumerable<TsvTable> tables, string outputDirectory)
    {
        var metadata = AuthoritativeCavesPopulationMetadata.Load(new(AuthoritativeCavesPopulationMetadata.CatalogId,
            AuthoritativeCavesPopulationMetadata.SchemaVersion, tables.ToArray(), schema: new(AuthoritativeCavesPopulationMetadata.SchemaId, AuthoritativeCavesPopulationMetadata.SchemaVersion)));
        var output = Path.GetFullPath(outputDirectory); RejectReparse(output);
        if (Path.Exists(output)) throw new IOException("Caves metadata output already exists.");
        var parent = Path.GetDirectoryName(output)!; Directory.CreateDirectory(parent);
        var staging = Path.Combine(parent, "." + Path.GetFileName(output) + ".caves-staging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try {
            var pack = metadata.ToContentPack();
            foreach (var table in pack.Tables) File.WriteAllText(Path.Combine(staging, table.SourcePath), CrLf(table.ToCanonicalTsv()), Utf8);
            var manifest = new { formatVersion = 1, id = pack.Id, version = pack.Version,
                schema = new { id = pack.Schema!.Id, version = pack.Schema.Version.ToString() } };
            File.WriteAllText(Path.Combine(staging, ContentPackLoader.ManifestFileName), CrLf(JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }) + "\n"), Utf8);
            var restored = LoadDirectory(staging);
            if (restored.Fingerprint != metadata.Fingerprint || restored.ManifestHash != metadata.ManifestHash) throw new InvalidDataException("Caves metadata changed during publication.");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var path in Directory.EnumerateFiles(staging).Order(StringComparer.Ordinal))
                hash.AppendData(Utf8.GetBytes(Path.GetFileName(path) + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) + "\n"));
            var tree = Convert.ToHexString(hash.GetHashAndReset());
            RejectReparse(staging); RejectReparse(output); Directory.Move(staging, output);
            return new(output, restored.Fingerprint, restored.ManifestHash, tree, pack.Tables.Count);
        } finally {
            if (Directory.Exists(staging)) { RequireFiles(staging, manifest: File.Exists(Path.Combine(staging, ContentPackLoader.ManifestFileName)), allowPartial: true); Directory.Delete(staging, true); }
        }
    }
    public static AuthoritativeCavesPopulationMetadata LoadDirectory(string directory)
    {
        RequireFiles(directory, manifest: true);
        // Validate the manifest envelope too: ContentPackLoader owns supported scalar/schema parsing.
        return AuthoritativeCavesPopulationMetadata.Load(ContentPackLoader.LoadManifestDirectory(directory));
    }
    public static AuthoritativeCavesPopulationMetadata LoadProfileDirectory(string profileDirectory)
    {
        var root = Path.Combine(Path.GetFullPath(profileDirectory), AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory);
        RejectReparse(root);
        var entries = Directory.EnumerateFileSystemEntries(root).ToArray();
        if (entries.Any(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
            || !entries.Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(
                new[] { ContentPackLoader.ManifestFileName, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory }.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Caves profile metadata has missing or unexpected entries.");
        RequireFiles(Path.Combine(root, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory), manifest: false);
        return AuthoritativeCavesPopulationMetadata.FromProfileSidecar(ContentPackLoader.LoadManifestDirectory(root));
    }
    private static void RequireFiles(string root, bool manifest, bool allowPartial = false)
    {
        RejectReparse(root);
        var expected = AuthoritativeCavesPopulationMetadata.TableNames.Concat(manifest ? [ContentPackLoader.ManifestFileName] : []).Order(StringComparer.Ordinal).ToArray();
        var files = Directory.EnumerateFileSystemEntries(root).Order(StringComparer.Ordinal).ToArray();
        if (files.Any(p => (File.GetAttributes(p) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            || (allowPartial ? files.Any(p => !expected.Contains(Path.GetFileName(p), StringComparer.Ordinal)) : !files.Select(Path.GetFileName).SequenceEqual(expected, StringComparer.Ordinal)))
            throw new InvalidDataException("Caves metadata requires exactly its regular flat-schema files.");
    }
    private static void RejectReparse(string path)
    {
        for (var d = new DirectoryInfo(path); d is not null; d = d.Parent)
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Caves metadata cannot traverse reparse points.");
    }
    private static string CrLf(string value) => value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
}
