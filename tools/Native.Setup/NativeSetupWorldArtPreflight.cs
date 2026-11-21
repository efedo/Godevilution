using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeObjectArt;

namespace Godevilution.Tools.Setup;

/** Read the existing world catalog inventories. A legacy RGBA atlas cannot satisfy schema 15. */
internal static class NativeSetupWorldArtPreflight
{
    internal static void Validate(string folder, string catalogPath)
    {
        ValidateCatalog(folder, catalogPath);
        if (folder != "native-objects") return;
        var directory = Path.GetDirectoryName(catalogPath)!;
        ValidateCatalog(folder, Path.Combine(directory, NativeObjectArtCompiler.CatacombsCatalogFileName));
        ValidateCatalog(folder, Path.Combine(directory, NativeObjectArtCompiler.CavesCatalogFileName));
        ValidateCatalog(folder, Path.Combine(directory, NativeObjectArtCompiler.HellCatalogFileName));
    }

    private static void ValidateCatalog(string folder, string catalogPath)
    {
        using var stream = File.OpenRead(catalogPath);
        if (stream.Length is <= 0 or > 64 * 1024 * 1024)
            throw new InvalidDataException($"Invalid world catalog size: {catalogPath}");
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        var directory = Path.GetDirectoryName(catalogPath)!;
        if (folder == "native-players") {
            var clips = root.GetProperty("clips");
            RequireEntries(clips, catalogPath);
            foreach (var clip in clips.EnumerateArray())
                ValidateAtlas(directory, clip.GetProperty("path").GetString(),
                    checked(clip.GetProperty("frameWidth").GetInt32() * clip.GetProperty("framesPerDirection").GetInt32()),
                    checked(clip.GetProperty("frameHeight").GetInt32() * 8));
        } else if (folder == "native-scenes") {
            var families = root.GetProperty("families");
            if (families.GetArrayLength() != 5)
                throw new InvalidDataException($"World catalog requires all five scene families: {catalogPath}");
            foreach (var family in families.EnumerateArray())
                ValidateAtlases(directory, family.GetProperty("atlases"));
        } else {
            ValidateAtlases(directory, root.GetProperty("atlases"));
            if (folder == "native-towners"
                && (!NativeTownerCatalog.TryParse(root.GetRawText(), out var towners, out _)
                    || towners?.HasWoundedTownsman != true))
                throw new InvalidDataException("The native Town pack is missing the Wounded Townsman.");
        }
    }

    private static void ValidateAtlases(string directory, JsonElement atlases)
    {
        RequireEntries(atlases, directory);
        foreach (var atlas in atlases.EnumerateArray())
            ValidateAtlas(directory, atlas.GetProperty("path").GetString(), atlas.GetProperty("width").GetInt32(), atlas.GetProperty("height").GetInt32());
    }

    private static void RequireEntries(JsonElement entries, string path)
    {
        if (entries.GetArrayLength() == 0)
            throw new InvalidDataException($"Empty world atlas inventory: {path}");
    }

    private static void ValidateAtlas(string directory, string? path, int width, int height)
    {
        if (!NativeSpriteCatalogFormat.IsPath(path) || !path!.EndsWith(".png", StringComparison.Ordinal))
            throw new InvalidDataException($"Invalid world atlas path: {path}");
        using var stream = File.OpenRead(Path.Combine(directory, path));
        if (stream.Length > 128 * 1024 * 1024 || !NativeWorldAtlasIndices.HasValidIndexPlane(stream, width, height))
            throw new InvalidDataException($"Missing or corrupt native index plane: {path}");
    }
}
