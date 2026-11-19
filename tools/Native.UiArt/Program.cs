using Devilution.Tools.NativeUiArt;
using Godevilution.Tools.Archive;

try {
    if (args is not [var archivePath, var assets, var output, ..] || args.Length > 4) {
        Console.Error.WriteLine("Native.UiArt <DIABDAT.MPQ> <open assets directory> <private output directory> [hellfire.mpq]");
        return 2;
    }

    using var archive = MpqArchive.Open(archivePath);
    using var expansion = args.Length == 4 ? MpqArchive.Open(args[3]) : null;
    var result = NativeUiArtCompiler.Import(new(assets, output, new(archive), expansion is null ? null : new(expansion)));
    Console.WriteLine($"Native UI pack {result.PackId}: {result.Sheets} sheets, {result.Palettes} palettes, {result.FontPages} font pages.");
    return 0;
} catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException) {
    Console.Error.WriteLine(exception.Message);
    return 1;
}
