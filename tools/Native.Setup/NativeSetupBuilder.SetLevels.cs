using Devilution.Client.PresentationAssets;
using Devilution.Diablo;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools.Setup;

public static partial class NativeSetupBuilder
{
    internal static string ExportSetLevels(MpqArchive archive, string assets, string profileDirectory)
    {
        var directory = Directory.CreateDirectory(Path.Combine(profileDirectory, AuthoritativeSetLevelAssets.DirectoryName));
        var source = new NativeArchiveSource(archive, assets);
        foreach (var path in AuthoritativeSetLevelAssets.Paths.Concat(AuthoritativeSetLevelAssets.BetrayerPaths))
            File.WriteAllBytes(Path.Combine(directory.FullName, Path.GetFileName(path)), source.ReadBounded(path, 65_536, "Quest set-level input"));
        var movie = new SmackerDecoder(source.ReadBounded("gendata/fprst3.smk", SmackerDecoder.MaximumSourceBytes, "Betrayer movie")).Video;
        using var speech = new MemoryStream(source.ReadBounded("sfx/monsters/laz01.wav",
            NativeWaveReader.MaximumFileBytes, "Betrayer greeting"));
        var wave = NativeWaveReader.ReadHeader(speech).Format;
        var movieTicks = ((long)movie.FrameTime * movie.Frames + 4999) / 5000;
        var greetingTicks = ((long)wave.Frames * 20 + wave.SampleRate - 1) / wave.SampleRate;
        File.WriteAllText(Path.Combine(directory.FullName, NativeBetrayerTiming.FileName),
            FormattableString.Invariant($"movie_ticks\tgreeting_ticks\r\n{movieTicks}\t{greetingTicks}\r\n"));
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
