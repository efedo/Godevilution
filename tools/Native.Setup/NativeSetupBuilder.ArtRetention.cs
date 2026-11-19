using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Devilution.Client.PresentationAssets;

namespace Godevilution.Tools.Setup;

public static partial class NativeSetupBuilder
{
    private static string ArtMarkerDirectory(string repositoryRoot)
        => Path.Combine(ClientAssetsDirectory(repositoryRoot), "native-scenes", ".native-art-current");

    // Importers build their own sibling of Setup's staging directory before that directory exists.
    private static readonly Regex ArtStagingName = new(
        @"^(?:\.(?<generation>setup-[0-9a-f]{16}(?:-[0-9a-f]{32})?)|\.\.(?<generation>setup-[0-9a-f]{16}(?:-[0-9a-f]{32})?)\.staging-[0-9a-f]{32})$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static string ArtBuildDirectory(string repositoryRoot)
        => Path.Combine(ClientAssetsDirectory(repositoryRoot), "native-scenes", ".native-art-builds");

    internal static FileStream LeaseArtBuild(string repositoryRoot, string generation)
    {
        if (!NativeArtLease.IsGeneration(generation))
            throw new ArgumentException("Invalid native art generation.", nameof(generation));
        var root = Directory.CreateDirectory(ArtBuildDirectory(repositoryRoot)).FullName;
        using var publication = NativeSetupProfilePublication.LockFile(ArtPublicationLockPath(repositoryRoot));
        RemoveAbandonedArtBuilds(repositoryRoot);
        // Establish the lease before any importer creates a scratch path. A crashed process
        // releases the handle even if it could not remove its lease file.
        return new FileStream(Path.Combine(root, generation + ".lease"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
    }

    private static void RemoveAbandonedArtBuilds(string repositoryRoot)
    {
        var root = ArtBuildDirectory(repositoryRoot);
        var scratches = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var pack in PackFolders) {
            var parent = Path.Combine(ClientAssetsDirectory(repositoryRoot), pack.Folder);
            if (!Directory.Exists(parent) || (File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                continue;
            foreach (var path in Directory.EnumerateDirectories(parent, ".*setup-*")) {
                var match = ArtStagingName.Match(Path.GetFileName(path));
                if (!match.Success) continue;
                var generation = match.Groups["generation"].Value;
                if (!scratches.TryGetValue(generation, out var paths))
                    scratches.Add(generation, paths = []);
                paths.Add(path);
            }
        }
        if (Directory.Exists(root)) {
            foreach (var lease in Directory.EnumerateFiles(root, "*.lease")) {
                var generation = Path.GetFileNameWithoutExtension(lease);
                if (NativeArtLease.IsGeneration(generation))
                    scratches.TryAdd(generation, []);
            }
        }
        foreach (var (generation, paths) in scratches) {
            var lease = Path.Combine(root, generation + ".lease");
            try {
                try {
                    using var probe = File.Open(lease, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                } catch (FileNotFoundException) {
                    // Scratch left by a previous setup or an importer whose lease disappeared on exit.
                } catch (DirectoryNotFoundException) {
                    // Scratch predating build leases.
                }
                foreach (var path in paths) {
                    if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                        Directory.Delete(path, recursive: true);
                }
                File.Delete(lease);
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                // A concurrent build owns this generation or its files are temporarily busy.
            }
        }
    }

    // Index marker paths, not generation names, so interruption before the marker switch still protects
    // the previous generation. Independent setup roots use the same immutable packs and publication lock.
    private static void RegisterArtCurrentMarker(string repositoryRoot, string statePath)
    {
        statePath = Path.GetFullPath(statePath);
        var directory = Directory.CreateDirectory(ArtMarkerDirectory(repositoryRoot)).FullName;
        var key = OperatingSystem.IsWindows() ? statePath.ToUpperInvariant() : statePath;
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        var registration = Path.Combine(directory, name + ".ref");
        if (File.Exists(registration))
            return;
        var temporary = registration + ".tmp";
        File.WriteAllText(temporary, statePath);
        File.Move(temporary, registration);
    }

    private static void RemoveUnreferencedArt(string repositoryRoot)
    {
        RemoveAbandonedArtBuilds(repositoryRoot);
        var retained = new HashSet<string>(StringComparer.Ordinal);
        var defaultMarker = Path.Combine(repositoryRoot, ".local", "godot", "native", StateFileName);
        try {
            ReadCurrentArt(defaultMarker, retained);
            foreach (var registration in Directory.EnumerateFiles(ArtMarkerDirectory(repositoryRoot), "*.ref")) {
                if (!ReadCurrentArt(File.ReadAllText(registration), retained))
                    File.Delete(registration);
            }
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            // An unreadable reference is not proof its packs can be reclaimed.
            return;
        }

        var scenes = Path.Combine(ClientAssetsDirectory(repositoryRoot), "native-scenes");
        var directories = PackFolders.Select(pack => Path.Combine(ClientAssetsDirectory(repositoryRoot), pack.Folder))
            .Where(Directory.Exists)
            .SelectMany(parent => Directory.EnumerateDirectories(parent, PackPrefix + "*"))
            .GroupBy(path => Path.GetFileName(path), StringComparer.Ordinal);
        foreach (var generation in directories) {
            if (!NativeArtLease.IsGeneration(generation.Key) || retained.Contains(generation.Key))
                continue;
            var scenePack = Path.Combine(scenes, generation.Key);
            try {
                if (Directory.Exists(scenePack)) {
                    if ((File.GetAttributes(scenePack) & FileAttributes.ReparsePoint) != 0)
                        continue;
                    // Keep the publication mutex held until deletion so a launcher cannot acquire a lease
                    // between this probe and the removal of the catalog.
                    try {
                        using var probe = File.Open(Path.Combine(scenePack, NativeArtLease.LeaseName),
                            FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    } catch (FileNotFoundException) {
                        // No client has leased this generation. Reclamation needs no new file on disk.
                    }
                }
                foreach (var path in generation.Where(path => path != scenePack).Append(scenePack)) {
                    if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                        Directory.Delete(path, recursive: true);
                }
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                // Either a client still holds this generation or a pack is temporarily busy.
            }
        }
    }

    private static bool ReadCurrentArt(string marker, HashSet<string> retained)
    {
        try {
            var state = JsonSerializer.Deserialize<NativeSetupState>(File.ReadAllText(marker), Json);
            if (state is not null) {
                foreach (var pack in new[] { state.PlayerPack, state.ScenePack, state.TownerPack, state.ObjectPack,
                    state.MonsterPack, state.ItemPack, state.MissilePack, state.UiPack, state.AudioPack, state.MoviePack }) {
                    var name = Path.GetFileName(Path.GetDirectoryName(pack));
                    if (NativeArtLease.IsGeneration(name))
                        retained.Add(name!);
                }
            }
        } catch (FileNotFoundException) {
            return false;
        } catch (DirectoryNotFoundException) {
            return false;
        } catch (JsonException) {
            // A malformed marker cannot be opened by a launcher.
        }
        return true;
    }
}
