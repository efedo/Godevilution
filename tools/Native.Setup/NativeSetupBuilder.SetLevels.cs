using Devilution.Client.PresentationAssets;
using Devilution.Diablo;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools.Setup;

public static partial class NativeSetupBuilder
{
    private static string ExportSetLevels(MpqArchive archive, string assets, string profileDirectory)
    {
        var directory = Directory.CreateDirectory(Path.Combine(profileDirectory, AuthoritativeSetLevelAssets.DirectoryName));
        var source = new NativeArchiveSource(archive, assets);
        foreach (var path in AuthoritativeSetLevelAssets.Paths)
            File.WriteAllBytes(Path.Combine(directory.FullName, Path.GetFileName(path)), source.ReadBounded(path, 65_536, "Quest set-level input"));
        return AuthoritativeSetLevelAssets.LoadDirectory(directory.FullName).Fingerprint;
    }

    private static void ValidateSetLevelPalettes(string catalogPath)
    {
        var pack = NativeUiPack.OpenDirectory(Path.GetDirectoryName(catalogPath)!);
        if (pack.Catalog.Palette("levels/l3data/l3pfoul.pal").IsEmpty
            || pack.Catalog.Palette("levels/l3data/l3pwater.pal").IsEmpty)
            throw new InvalidDataException("Native setup is missing the two Poisoned Water palettes.");
    }
}
