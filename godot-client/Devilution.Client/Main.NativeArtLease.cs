using Devilution.Client.PresentationAssets;
using Godot;
using Environment = System.Environment;

namespace Devilution.Client;

public partial class Main
{
    private FileStream? nativeArtLease;

    private static FileStream? LeaseNativeArt()
    {
        var resource = Environment.GetEnvironmentVariable(NativeSceneAssets.ManifestEnvironmentVariable);
        if (string.IsNullOrEmpty(resource))
            return null;
        var catalog = ProjectSettings.GlobalizePath(resource);
        var generation = Path.GetDirectoryName(catalog);
        if (!NativeArtLease.IsGeneration(Path.GetFileName(generation)))
            return null;

        try {
            var publicationPath = Path.Combine(Path.GetDirectoryName(generation!)!, NativeArtLease.LockName);
            using var publication = NativeArtLease.LockPublication(publicationPath);
            return File.Exists(catalog) ? NativeArtLease.Open(generation!) : null;
        } catch (IOException exception) when (File.Exists(catalog)) {
            // Staged and installed copies may be read-only or omit the private lock files.
            GD.PushWarning($"Could not lease native art: {exception.Message}");
            return null;
        } catch (UnauthorizedAccessException exception) {
            GD.PushWarning($"Could not lease native art: {exception.Message}");
            return null;
        }
    }
}
