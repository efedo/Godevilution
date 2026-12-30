using System.Security.Cryptography;
using System.Text;

namespace Godevilution.Tools.Setup;

/**
 * Identifies one native setup build. It changes when the archive, an open asset
 * the build reads, the base content, or any tool or game-module source (and so
 * any profile schema) changes. The archive is identified by path, size and time
 * so an unchanged launch does not hash hundreds of megabytes.
 */
public static class NativeSetupFingerprint
{
    public const int SchemaVersion = 27; // Fills the always-magic item list, which also selects the native item dice.

    /** Repository-relative inputs; directories are hashed recursively without bin/obj. */
    public static IReadOnlyList<string> InputPaths { get; } = [
        "assets/txtdata",
        "assets/fonts",
        "assets/data",
        "assets/gendata",
        "assets/ui_art",
        "assets/levels/towndata/automap.dun",
        "server/content/base",
        "server/src/Devilution.Data",
        "server/src/Devilution.Domain",
        "server/src/Devilution.Engine",
        "server/src/Devilution.Diablo",
        "tools/Cathedral.Playtest",
        "tools/Native.Archive",
        "tools/Native.PlayerArt",
        "godot-client/Devilution.Client/PresentationAssets/NativeWorldAtlasIndices.cs",
        "tools/Native.SceneArt",
        "tools/Native.TownerArt",
        "godot-client/Devilution.Client/PresentationAssets/NativeTownerPickingData.cs",
        "tools/Native.ObjectArt",
        "godot-client/Devilution.Client/PresentationAssets/NativeObjectArtDefinitions.cs",
        "tools/Native.MonsterArt",
        "tools/Native.ItemArt",
        "godot-client/Devilution.Client/PresentationAssets/NativeItemOutlineRaster.cs",
        "tools/Native.MissileArt",
        "tools/Native.UiArt",
        "tools/Native.Audio",
        "mods/Hellfire/txtdata/sound/effects.tsv",
        "godot-client/Devilution.Client/PresentationAssets/NativeAudioCatalog.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeAudioPack.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeAudioWave.cs",
        "legacy-native/game/items/items.cpp",
        "godot-client/Devilution.Client/PresentationAssets/NativeSpriteCatalogData.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeSpriteCatalog.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeMonsterCatalogData.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeObjectArtDefinitions.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeDungeonArtScope.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeUiCatalogData.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeUiCatalog.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeUiPack.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeUiAutomapData.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeMoviePack.cs",
        "godot-client/Devilution.Client/PresentationAssets/NativeTownerCatalog.cs",
        "tools/Native.Setup",
    ];

    private static readonly string[] ExcludedSegments = ["bin", "obj", ".vs"];

    public static string Compute(string repositoryRoot, string archivePath)
    {
        var archive = new FileInfo(archivePath);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, $"schema\t{SchemaVersion}");
        Append(hash, $"archive\t{archive.FullName}\t{archive.Length}\t{archive.LastWriteTimeUtc.Ticks}");
        if (Devilution.Tools.NativeMissileArt.NativeMissileArtCompiler.FindPlayerStatusArchive(archivePath) is { } statusPath) {
            var status = new FileInfo(statusPath);
            Append(hash, $"player-status-archive\t{status.FullName}\t{status.Length}\t{status.LastWriteTimeUtc.Ticks}");
        }
        foreach (var path in Devilution.Tools.NativeAudio.NativeAudioCompiler.FindExpansionArchives(archivePath)) {
            var supplemental = new FileInfo(path);
            Append(hash, $"audio-archive\t{supplemental.FullName}\t{supplemental.Length}\t{supplemental.LastWriteTimeUtc.Ticks}");
        }
        foreach (var (relative, content) in InputFiles(repositoryRoot)) {
            using var input = File.OpenRead(content);
            Append(hash, $"file\t{relative}\t{Convert.ToHexString(SHA256.HashData(input))}");
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    /** Repository-relative '/' names with their full paths, in ordinal order. */
    public static IEnumerable<(string Relative, string FullPath)> InputFiles(string repositoryRoot)
    {
        var root = Path.GetFullPath(repositoryRoot);
        var files = new List<(string, string)>();
        // These folders can supply UI overlays, game palettes, or expansion screens.
        var optionalUiFolders = new[] { "assets/ctrlpan", "assets/items", "assets/levels", "assets/nlevels" };
        foreach (var input in InputPaths.Concat(optionalUiFolders.Where(folder => Directory.Exists(Path.Combine(root, folder))))) {
            var path = Path.Combine(root, input);
            if (File.Exists(path)) {
                files.Add((input, path));
            } else if (Directory.Exists(path)) {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)) {
                    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    if (!relative.Split('/').Any(segment => ExcludedSegments.Contains(segment, StringComparer.OrdinalIgnoreCase)))
                        files.Add((relative, file));
                }
            } else {
                throw new FileNotFoundException($"Native setup input '{input}' is missing.");
            }
        }
        // NativeArchiveSource also resolves loose PCM WAVs before archive entries.
        foreach (var folder in new[] { "assets/sfx", "assets/monsters", "assets/music" }) {
            var path = Path.Combine(root, folder);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.EnumerateFiles(path, "*.wav", SearchOption.AllDirectories)) {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (!relative.Split('/').Any(segment => ExcludedSegments.Contains(segment, StringComparer.OrdinalIgnoreCase)))
                    files.Add((relative, file));
            }
        }

        // Loose art changes setup inputs, and the MP3 intro is also a native full-soundtrack marker.
        foreach (var relative in new[] { "assets/missiles/reflect.cl2", "assets/plrgfx/infra.trn", "assets/music/dintro.mp3" }) {
            var path = Path.Combine(root, relative);
            if (File.Exists(path)) files.Add((relative, path));
        }
        return files.DistinctBy(file => file.Item1, StringComparer.Ordinal).OrderBy(file => file.Item1, StringComparer.Ordinal);
    }

    private static void Append(IncrementalHash hash, string line) => hash.AppendData(Encoding.UTF8.GetBytes(line + "\n"));
}
