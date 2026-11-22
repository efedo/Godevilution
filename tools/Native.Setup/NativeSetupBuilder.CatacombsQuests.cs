using Devilution.Client.PresentationAssets;
using Devilution.Diablo;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools.Setup;

public static partial class NativeSetupBuilder
{
    private static string ExportCatacombsQuestAssets(MpqArchive archive, string profileDirectory)
    {
        var directory = Directory.CreateDirectory(Path.Combine(profileDirectory, AuthoritativeCatacombsQuestAssets.DirectoryName));
        foreach (var name in AuthoritativeCatacombsQuestAssets.FileNames)
            File.WriteAllBytes(Path.Combine(directory.FullName, name), archive.ReadFile($"levels\\l2data\\{name}"));
        using var speech = new MemoryStream(archive.ReadFile(@"sfx\monsters\zhar02.wav"), writable: false);
        var duration = NativeWaveReader.ReadHeader(speech).Format.DurationSeconds;
        File.WriteAllText(Path.Combine(directory.FullName, AuthoritativeCatacombsQuestAssets.ZharSpeechFileName),
            Math.Ceiling(duration * 20).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\n");
        return AuthoritativeCatacombsQuestAssets.LoadDirectory(directory.FullName).Fingerprint;
    }
}
