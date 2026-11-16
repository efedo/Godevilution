namespace Devilution.Tools.NativeMissileArt;

internal static class Program
{
    private static int Main(string[] args)
    {
        try {
            if (args.Length == 0 || args.Contains("--help", StringComparer.Ordinal)) {
                PrintUsage();
                return args.Length == 0 ? 2 : 0;
            }

            string? sourceRoot = null;
            string? archivePath = null;
            string? assetsDirectory = null;
            string? textDataRoot = null;
            string? outputRoot = null;
            string? monsterMissilesTable = null;
            var profiles = new List<string>();
            for (var index = 0; index < args.Length; index++) {
                var option = args[index];
                if (index + 1 >= args.Length)
                    throw new ArgumentException($"Option '{option}' requires a value.");
                var value = args[++index];
                switch (option) {
                case "--source-root":
                    sourceRoot = SetOnce(sourceRoot, value, option);
                    break;
                case "--archive":
                    archivePath = SetOnce(archivePath, value, option);
                    break;
                case "--assets-directory":
                    assetsDirectory = SetOnce(assetsDirectory, value, option);
                    break;
                case "--text-data-root":
                    textDataRoot = SetOnce(textDataRoot, value, option);
                    break;
                case "--monster-missiles-table":
                    monsterMissilesTable = SetOnce(monsterMissilesTable, value, option);
                    break;
                case "--profile-directory":
                    profiles.Add(value);
                    break;
                case "--output-root":
                    outputRoot = SetOnce(outputRoot, value, option);
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{option}'.");
                }
            }

            if ((sourceRoot is null) == (archivePath is null) || (assetsDirectory is not null && archivePath is null))
                throw new ArgumentException("Supply exactly one of --source-root or --archive; --assets-directory requires --archive.");
            using var archive = archivePath is null ? null : Godevilution.Tools.Archive.MpqArchive.Open(archivePath);
            var statusPath = archivePath is null ? null : NativeMissileArtCompiler.FindPlayerStatusArchive(archivePath);
            using var statusArchive = statusPath is null ? null : Godevilution.Tools.Archive.MpqArchive.Open(statusPath);
            var result = NativeMissileArtCompiler.Import(new NativeMissileImportOptions(
                sourceRoot ?? string.Empty,
                textDataRoot ?? throw new ArgumentException("--text-data-root is required."),
                profiles,
                outputRoot ?? throw new ArgumentException("--output-root is required."),
                archive is null ? null : new Godevilution.Tools.Archive.NativeArchiveSource(archive, assetsDirectory), monsterMissilesTable,
                statusArchive is null ? null : new Godevilution.Tools.Archive.NativeArchiveSource(statusArchive)));
            Console.WriteLine($"Published {result.Graphics} native missile graphics.");
            Console.WriteLine($"Pack: {result.PackId}");
            Console.WriteLine($"Output: {result.OutputDirectory}");
            return 0;
        } catch (Exception exception) when (exception is ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException) {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static string SetOnce(string? current, string value, string option)
    {
        if (current is not null)
            throw new ArgumentException($"Option '{option}' may be supplied only once.");
        return value;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Native missile art importer");
        Console.WriteLine("  --source-root <extracted-original-files> | --archive <DIABDAT.MPQ> [--assets-directory <repository-assets>]");
        Console.WriteLine("  --text-data-root <repository-assets/txtdata>");
        Console.WriteLine("  --monster-missiles-table <server/content/base/monster_missiles.tsv> (defaults relative to repository text data)");
        Console.WriteLine("  --profile-directory <verified-native-profile> (repeatable)");
        Console.WriteLine("  --output-root <new-directory>");
    }
}
