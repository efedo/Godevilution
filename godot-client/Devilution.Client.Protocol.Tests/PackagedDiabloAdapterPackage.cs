using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Godevilution.Server.Diablo.Package;

namespace Devilution.Client.Protocol.Tests;

/** Creates a disposable production adapter package for live protocol tests. */
internal sealed class PackagedDiabloAdapterPackage : IDisposable
{
    public PackagedDiabloAdapterPackage(string version = "0.1.0", string? hostAssembly = null)
    {
        Version = version;
        Root = Path.Combine(
            Path.GetTempPath(),
            $"godevilution-live-diablo-package-{Guid.NewGuid():N}");
        var hostDirectory = hostAssembly is null ? null : Path.GetDirectoryName(Path.GetFullPath(hostAssembly));
        // The package loader verifies the exact assemblies loaded by the selected host.
        string HostArtifact(Assembly assembly) => hostDirectory is null ? assembly.Location
            : Path.Combine(hostDirectory, Path.GetFileName(assembly.Location));

        Directory.CreateDirectory(Root);
        try {
            var files = new[] {
                ("adapter.dll", typeof(PackagedDiabloAuthoritativeGameHostAdapterFactory).Assembly.Location),
                ("server-diablo.dll", HostArtifact(typeof(Devilution.Server.Gameplay.DiabloAuthoritativeGameHostAdapterFactory).Assembly)),
                ("diablo.dll", HostArtifact(typeof(Devilution.Diablo.DiabloModule).Assembly)),
                ("domain.dll", HostArtifact(typeof(Devilution.Domain.Protocol.AuthoritativeLevelIdentityRules).Assembly)),
            };
            foreach (var (name, source) in files)
                File.Copy(source, Path.Combine(Root, name));

            var manifest = new {
                formatVersion = 1,
                id = "godevilution-diablo-package",
                version,
                assembly = "adapter.dll",
                assemblySha256 = Hash(Path.Combine(Root, "adapter.dll")),
                factoryType = "Godevilution.Server.Diablo.Package.PackagedDiabloAuthoritativeGameHostAdapterFactory",
                sharedContracts = new Dictionary<string, string>(StringComparer.Ordinal) {
                    ["Devilution.Data"] = Hash(HostArtifact(typeof(Devilution.Data.ContentManifest).Assembly)),
                    ["Devilution.Engine"] = Hash(HostArtifact(typeof(Devilution.Engine.IGameplayModule).Assembly)),
                    ["Devilution.Server.Host"] = Hash(HostArtifact(typeof(Devilution.Server.Host.IAuthoritativeGameHostAdapterFactory).Assembly)),
                    ["Devilution.Protocol"] = Hash(HostArtifact(typeof(Devilution.Protocol.V1.Command).Assembly)),
                    ["Google.Protobuf"] = Hash(HostArtifact(typeof(Google.Protobuf.IMessage).Assembly)),
                },
                dependencies = new[] {
                    new { assembly = "server-diablo.dll", assemblySha256 = Hash(Path.Combine(Root, "server-diablo.dll")) },
                    new { assembly = "diablo.dll", assemblySha256 = Hash(Path.Combine(Root, "diablo.dll")) },
                    new { assembly = "domain.dll", assemblySha256 = Hash(Path.Combine(Root, "domain.dll")) },
                },
            };
            File.WriteAllText(
                Path.Combine(Root, "game-host-adapter.json"),
                JsonSerializer.Serialize(manifest));
        } catch {
            Dispose();
            throw;
        }
    }

    public string Root { get; }

    public string Version { get; }

    public void Dispose()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }

    private static string Hash(string path)
        => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
