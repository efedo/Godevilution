using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Devilution.Client.PresentationAssets;

namespace Godevilution.Tools.Setup;

public static partial class NativeSetupBuilder
{
    private static string ArtMarkerDirectory(string repositoryRoot)
        => Path.Combine(ClientAssetsDirectory(repositoryRoot), "native-scenes", ".native-art-current");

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
                    state.MonsterPack, state.ItemPack, state.MissilePack, state.UiPack, state.AudioPack }) {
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
