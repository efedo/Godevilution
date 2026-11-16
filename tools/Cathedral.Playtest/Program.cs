using System.Globalization;
using Devilution.Data;
using Devilution.Diablo;

namespace Godevilution.Tools;

/** Explicit offline pack compilation; neither installation discovery nor archive loading. */
internal static class Program
{
    private const string Usage = "Cathedral.Playtest --base-directory <pack> --geometry-directory <semantic TSVs> --output-directory <new directory> [--seed <uint32>]";
    private const string DepthUsage = "Cathedral.Playtest --base-directory <pack> --geometry-directory <semantic TSVs> --output-directory <new directory> --depth-seeds <seed1,seed2,seed3,seed4> [--placement-policy <none|authored-diagnostic>] [--diagnostic-drop-item <item_symbol>] [--town-portal-route town-portal-preview --town-loop-preview-directory <pack> --town-portal-preview-directory <pack>]";
    private const string DoorUsage = "Cathedral.Playtest --base-directory <pack> --geometry-directory <semantic TSVs> --output-directory <new directory> --depth-seeds <seed1,seed2,seed3,seed4> --cathedral-doors [--placement-policy <none|authored-diagnostic>]";
    private const string PopulationMetadataUsage = "Cathedral.Playtest --compile-population-metadata --metadata-directory <complete semantic TSVs> --output-directory <new directory>";
    private const string CavesPopulationMetadataUsage = "Cathedral.Playtest --compile-caves-population-metadata --metadata-directory <complete semantic TSVs> --output-directory <new directory>";
    private const string HellPopulationMetadataUsage = "Cathedral.Playtest --compile-hell-population-metadata --metadata-directory <complete semantic TSVs> --output-directory <new directory>";
    private const string CatacombsPopulationMetadataUsage = "Cathedral.Playtest --compile-catacombs-population-metadata --metadata-directory <complete semantic TSVs> --output-directory <new directory>";
    private const string NativePopulationUsage = "Cathedral.Playtest --native-cathedral-population --base-directory <pack> --geometry-directory <semantic TSVs> --metadata-directory <complete population pack> --monster-runtime-table <TSV> --inventory-footprints <captured TSV> --output-directory <new directory> --depth-seeds 2588,2588,1,4294967295";
    private const string NativeDepthProgressionUsage = "Cathedral.Playtest --native-cathedral-depth-progression --base-directory <pack> --geometry-directory <semantic TSVs> --metadata-directory <complete population pack> --monster-runtime-table <TSV> --inventory-footprints <captured TSV> --output-directory <new directory> --depth-seeds 2588,2588,1,4294967295";
    private const string NativeClassProgressionUsage = NativeDepthProgressionUsage + " --native-class <warrior|sorcerer>";
    private const string NativeSourceExportUsage = "Cathedral.Playtest --export-native-sources --archive <DIABDAT.MPQ> --assets-directory <assets> --output-directory <new directory>";
    private const string NativeTownProgressionUsage = "Cathedral.Playtest --native-cathedral-town-progression --class-profile-directory <compiled format-4 profile> --town-source-directory <extracted Town source> --roster-table <towners.tsv> --output-directory <new directory> --town-seed <uint32>";

    public static int Main(string[] args)
    {
        try {
            if (args is ["--help"]) {
                Console.WriteLine(Usage);
                Console.WriteLine(DepthUsage);
                Console.WriteLine(DoorUsage);
                Console.WriteLine(PopulationMetadataUsage);
                Console.WriteLine(CatacombsPopulationMetadataUsage);
                Console.WriteLine(CavesPopulationMetadataUsage);
                Console.WriteLine(HellPopulationMetadataUsage);
                Console.WriteLine(NativePopulationUsage);
                Console.WriteLine(NativePopulationUsage.Replace("--native-cathedral-population", "--native-cathedral-progression"));
                Console.WriteLine(NativeDepthProgressionUsage);
                Console.WriteLine(NativeClassProgressionUsage);
                Console.WriteLine(NativeTownProgressionUsage);
                Console.WriteLine(NativeSourceExportUsage);
                return 0;
            }
            if (args.Contains("--export-native-sources", StringComparer.Ordinal))
                return ExportNativeSources(args);
            if (args.Contains("--native-cathedral-town-progression", StringComparer.Ordinal))
                return CompileNativeTownProgression(args);
            if (args.Contains("--native-cathedral-population", StringComparer.Ordinal)
                || args.Contains("--native-cathedral-progression", StringComparer.Ordinal)
                || args.Contains("--native-cathedral-depth-progression", StringComparer.Ordinal))
                return CompileNativePopulation(args);
            if (args.Contains("--compile-hell-population-metadata", StringComparer.Ordinal))
                return CompilePopulationMetadata(args, hell: true);
            if (args.Contains("--compile-caves-population-metadata", StringComparer.Ordinal))
                return CompilePopulationMetadata(args, caves: true);
            if (args.Contains("--compile-catacombs-population-metadata", StringComparer.Ordinal))
                return CompilePopulationMetadata(args, catacombs: true);
            if (args.Contains("--compile-population-metadata", StringComparer.Ordinal))
                return CompilePopulationMetadata(args);
            if (args.Contains("--cathedral-doors", StringComparer.Ordinal))
                return CompileDoors(args);
            if (args.Contains("--depth-seeds", StringComparer.Ordinal))
                return CompileDepths(args);
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var index = 0; index < args.Length; index += 2) {
                if (index + 1 >= args.Length || args[index] is not ("--base-directory" or "--geometry-directory" or "--output-directory" or "--seed")
                    || string.IsNullOrWhiteSpace(args[index + 1]) || !values.TryAdd(args[index], args[index + 1]))
                    throw new ArgumentException(Usage);
            }
            if (!values.TryGetValue("--base-directory", out var baseDirectory)
                || !values.TryGetValue("--geometry-directory", out var geometryDirectory)
                || !values.TryGetValue("--output-directory", out var outputDirectory))
                throw new ArgumentException(Usage);
            var seed = 2588U;
            if (values.TryGetValue("--seed", out var text)
                && !uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out seed))
                throw new ArgumentException("The seed must be an unsigned 32-bit integer.");

            var basePack = ContentPackLoader.LoadManifestDirectory(baseDirectory);
            var geometry = ContentPackLoader.LoadDirectory("explicit-cathedral-geometry", "1", geometryDirectory);
            var pieces = geometry.Tables.SingleOrDefault(table => table.SourcePath == AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath)
                ?? throw new InvalidDataException("Missing explicit native_dun_piece_definitions.tsv.");
            var properties = geometry.Tables.SingleOrDefault(table => table.SourcePath == AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath)
                ?? throw new InvalidDataException("Missing explicit native_dun_tile_properties.tsv.");
            var profile = CathedralL1PlaytestCompiler.Compile(new CathedralL1PlaytestCompilerOptions(
                basePack, outputDirectory, pieces.ToCanonicalTsv(), properties.ToCanonicalTsv(), seed));
            Console.WriteLine($"Compiled diagnostic Cathedral profile: {Path.GetFullPath(outputDirectory)}");
            Console.WriteLine($"Content manifest: {profile.ContentManifestHash}");
            Console.WriteLine("Native geometry; authored diagnostic population. This is not campaign or native population parity.");
            return 0;
        } catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or InvalidOperationException or InvalidDataException or NotSupportedException) {
            Console.Error.WriteLine($"Cathedral profile compilation failed: {exception.Message}");
            return 1;
        }
    }

    private static int CompileNativeTownProgression(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var selected = false;
        for (var index = 0; index < args.Length; index++) {
            if (args[index] == "--native-cathedral-town-progression") {
                if (selected)
                    throw new ArgumentException(NativeTownProgressionUsage);
                selected = true;
            } else if (args[index] is not ("--class-profile-directory" or "--town-source-directory"
                or "--roster-table" or "--output-directory" or "--town-seed")
                || index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1])
                || !values.TryAdd(args[index], args[++index])) {
                throw new ArgumentException(NativeTownProgressionUsage);
            }
        }
        if (!selected
            || !values.TryGetValue("--class-profile-directory", out var classProfileDirectory)
            || !values.TryGetValue("--town-source-directory", out var townSourceDirectory)
            || !values.TryGetValue("--roster-table", out var rosterTablePath)
            || !values.TryGetValue("--output-directory", out var outputDirectory)
            || !values.TryGetValue("--town-seed", out var seedText)
            || !uint.TryParse(seedText, NumberStyles.None, CultureInfo.InvariantCulture, out var seed))
            throw new ArgumentException(NativeTownProgressionUsage);

        RejectNativeOutputInputOverlap(outputDirectory,
            [classProfileDirectory, townSourceDirectory, rosterTablePath]);
        var profile = CathedralNativeTownPlaytestCompiler.Compile(
            new CathedralNativeTownPlaytestCompilerOptions(
                classProfileDirectory, townSourceDirectory, rosterTablePath, outputDirectory, seed));
        Console.WriteLine($"Compiled explicit native Town profile: {Path.GetFullPath(outputDirectory)}");
        Console.WriteLine($"Town seed: {profile.TownInitialSeed}; content manifest: {profile.ContentManifestHash}");
        Console.WriteLine("Format 5 adds semantic Town geometry to a qualified class-progression profile; it does not change format-4 profiles.");
        return 0;
    }

    /** Writes the native profile compiler inputs from the player's archive and the open assets. */
    private static int ExportNativeSources(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var selected = false;
        for (var index = 0; index < args.Length; index++) {
            if (args[index] == "--export-native-sources") {
                if (selected)
                    throw new ArgumentException(NativeSourceExportUsage);
                selected = true;
            } else if (args[index] is not ("--archive" or "--assets-directory" or "--output-directory")
                || index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1])
                || !values.TryAdd(args[index], args[++index])) {
                throw new ArgumentException(NativeSourceExportUsage);
            }
        }
        if (!selected || !values.TryGetValue("--archive", out var archivePath)
            || !values.TryGetValue("--assets-directory", out var assetsDirectory)
            || !values.TryGetValue("--output-directory", out var outputDirectory))
            throw new ArgumentException(NativeSourceExportUsage);
        RejectNativeOutputInputOverlap(outputDirectory, [archivePath, assetsDirectory]);
        var output = Path.GetFullPath(outputDirectory);
        if (Path.Exists(output))
            throw new IOException("The native source export output must be a new path.");
        using var archive = Godevilution.Tools.Archive.MpqArchive.Open(archivePath);
        var layout = NativeSourceExport.Write(archive, assetsDirectory, output);
        Console.WriteLine($"Exported native profile sources: {output}");
        Console.WriteLine($"Geometry: {layout.GeometryDirectory}");
        Console.WriteLine($"Population metadata sources: {layout.MetadataDirectory}");
        Console.WriteLine($"Monster runtime: {layout.MonsterRuntimeTable}; footprints: {layout.InventoryFootprintTable}");
        Console.WriteLine($"Town sources: {layout.TownSourceDirectory}");
        Console.WriteLine("Retail-derived output; keep it local and never commit or upload it.");
        return 0;
    }

    private static int CompilePopulationMetadata(string[] args, bool catacombs = false, bool caves = false, bool hell = false)
    {
        var mode = hell ? "--compile-hell-population-metadata" : caves ? "--compile-caves-population-metadata" : catacombs ? "--compile-catacombs-population-metadata" : "--compile-population-metadata";
        var usage = hell ? HellPopulationMetadataUsage : caves ? CavesPopulationMetadataUsage : catacombs ? CatacombsPopulationMetadataUsage : PopulationMetadataUsage;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var flag = false;
        for (var index = 0; index < args.Length; index++) {
            if (args[index] == mode) {
                if (flag) throw new ArgumentException(usage);
                flag = true;
            } else if (args[index] is not ("--metadata-directory" or "--output-directory")
                || index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1])
                || !values.TryAdd(args[index], args[++index])) {
                throw new ArgumentException(usage);
            }
        }
        if (!flag || !values.TryGetValue("--metadata-directory", out var input)
            || !values.TryGetValue("--output-directory", out var output))
            throw new ArgumentException(usage);
        if (hell) {
            var receipt = HellPopulationMetadataCompiler.CompileDirectory(input, output);
            Console.WriteLine($"Compiled complete Hell population metadata: {receipt.OutputDirectory}");
            Console.WriteLine($"Metadata: {receipt.Fingerprint}; manifest: {receipt.ManifestHash}");
        } else if (caves) {
            var receipt = CavesPopulationMetadataCompiler.CompileDirectory(input, output);
            Console.WriteLine($"Compiled complete Caves population metadata: {receipt.OutputDirectory}");
            Console.WriteLine($"Metadata: {receipt.Fingerprint}; manifest: {receipt.ManifestHash}");
        } else if (catacombs) {
            var receipt = CatacombsPopulationMetadataCompiler.CompileDirectory(input, output);
            Console.WriteLine($"Compiled complete Catacombs population metadata: {receipt.OutputDirectory}");
            Console.WriteLine($"Metadata: {receipt.MetadataFingerprint}; manifest: {receipt.ManifestHash}");
        } else {
            var receipt = CathedralPopulationMetadataCompiler.CompileDirectory(input, output);
            Console.WriteLine($"Compiled complete Cathedral population metadata: {receipt.OutputDirectory}");
            Console.WriteLine($"Metadata: {receipt.MetadataFingerprint}; manifest: {receipt.ManifestHash}");
        }
        Console.WriteLine("MPQ-free metadata only; no runtime activation or playable population claim.");
        return 0;
    }

    private static int CompileNativePopulation(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var mode = 0;
        var progression = args.Contains("--native-cathedral-progression", StringComparer.Ordinal);
        var depthProgression = args.Contains("--native-cathedral-depth-progression", StringComparer.Ordinal);
        var classBound = args.Contains("--native-class", StringComparer.Ordinal);
        var requestedFlag = progression ? "--native-cathedral-progression"
            : depthProgression ? "--native-cathedral-depth-progression" : "--native-cathedral-population";
        var usage = classBound ? NativeClassProgressionUsage : depthProgression ? NativeDepthProgressionUsage : progression
            ? NativePopulationUsage.Replace("--native-cathedral-population", "--native-cathedral-progression")
            : NativePopulationUsage;
        var progressionMode = progression || depthProgression;
        for (var index = 0; index < args.Length; index++) {
            if (args[index] is "--native-cathedral-population" or "--native-cathedral-progression" or "--native-cathedral-depth-progression") {
                if (mode != 0 || args[index] != requestedFlag) throw new ArgumentException(usage);
                mode = args[index] == "--native-cathedral-depth-progression" ? 3
                    : args[index] == "--native-cathedral-progression" ? 2 : 1;
            } else if (args[index] is not ("--base-directory" or "--geometry-directory"
                or "--metadata-directory" or "--monster-runtime-table" or "--inventory-footprints"
                or "--output-directory" or "--depth-seeds" or "--native-class")
                || index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1])
                || !values.TryAdd(args[index], args[++index])) {
                throw new ArgumentException(usage);
            }
        }
        string? nativeClassSymbol = null;
        if (values.TryGetValue("--native-class", out var requestedClass)) {
            if (!depthProgression)
                throw new ArgumentException("--native-class is supported only with --native-cathedral-depth-progression.");
            nativeClassSymbol = requestedClass.ToLowerInvariant();
            if (nativeClassSymbol is not ("warrior" or "sorcerer"))
                throw new ArgumentException("--native-class accepts only warrior or sorcerer.");
        }
        if (mode == 0
            || !values.TryGetValue("--base-directory", out var baseDirectory)
            || !values.TryGetValue("--geometry-directory", out var geometryDirectory)
            || !values.TryGetValue("--metadata-directory", out var metadataDirectory)
            || !values.TryGetValue("--monster-runtime-table", out var runtimePath)
            || !values.TryGetValue("--inventory-footprints", out var footprintsPath)
            || !values.TryGetValue("--output-directory", out var outputDirectory)
            || !values.TryGetValue("--depth-seeds", out var seedText))
            throw new ArgumentException(usage);

        var seedParts = seedText.Split(',', StringSplitOptions.TrimEntries);
        if (seedParts.Length != 4
            || seedParts.Any(part => !uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            throw new ArgumentException("Native population requires four unsigned 32-bit depth seeds.");
        var seeds = seedParts.Select(part => uint.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        if (!CathedralNativePopulationPlaytestCompiler.HasSupportedDepthSeeds(seeds))
            throw new ArgumentException(CathedralNativePopulationPlaytestCompiler.SupportedDepthSeedErrorMessage);
        RejectNativeOutputInputOverlap(outputDirectory,
            [baseDirectory, geometryDirectory, metadataDirectory, runtimePath, footprintsPath]);

        var basePack = ContentPackLoader.LoadManifestDirectory(baseDirectory);
        var metadataPack = ContentPackLoader.LoadManifestDirectory(metadataDirectory);
        var metadata = AuthoritativeCathedralPopulationMetadata.Load(metadataPack);
        var runtimeTable = TsvTable.Parse(
            AuthoritativeCathedralMonsterRuntimeCatalog.TableName,
            File.ReadAllText(runtimePath));
        var runtime = AuthoritativeCathedralMonsterRuntimeCatalog.LoadTable(runtimeTable);
        var footprints = TsvTable.Parse(
            "native-rogue-l1-inventory.tsv",
            File.ReadAllText(footprintsPath));
        var geometry = ContentPackLoader.LoadDirectory("explicit-cathedral-geometry", "1", geometryDirectory);
        var pieces = geometry.Tables.SingleOrDefault(table =>
                table.SourcePath == AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath)
            ?? throw new InvalidDataException("Missing explicit native_dun_piece_definitions.tsv.");
        var properties = geometry.Tables.SingleOrDefault(table =>
                table.SourcePath == AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath)
            ?? throw new InvalidDataException("Missing explicit native_dun_tile_properties.tsv.");
        if (geometry.Tables.Count != 2 || geometry.Assets.Count != 0)
            throw new InvalidDataException("Native population requires exactly the two supported Cathedral geometry tables.");

        Func<CathedralNativePopulationPlaytestCompilerOptions, CathedralNativePopulationPlaytestCompiler.Profile> compile = nativeClassSymbol is not null
            ? CathedralNativePopulationPlaytestCompiler.CompileClassProgression
            : depthProgression
            ? CathedralNativePopulationPlaytestCompiler.CompileDepthProgression
            : progressionMode ? CathedralNativePopulationPlaytestCompiler.CompileProgression
            : CathedralNativePopulationPlaytestCompiler.Compile;
        var profile = compile(
            new CathedralNativePopulationPlaytestCompilerOptions(
                basePack,
                metadata,
                runtime,
                footprints,
                outputDirectory,
                pieces.ToCanonicalTsv(),
                properties.ToCanonicalTsv(),
                seeds) { NativeClassSymbol = nativeClassSymbol });
        Console.WriteLine($"Compiled explicit native Cathedral {(nativeClassSymbol is not null ? $"{nativeClassSymbol} Town/L1-L4" : depthProgression ? "Town/L1-L4" : progression ? "Town/L1/L2" : "L1")} profile: {Path.GetFullPath(outputDirectory)}");
        Console.WriteLine($"Content manifest: {profile.ContentManifestHash}");
        Console.WriteLine($"This output requests the explicit {profile.HeroClassSymbol}/single-player adapter; it is not an acceptance or native-runtime claim.");
        return 0;
    }

    private static void RejectNativeOutputInputOverlap(string outputDirectory, IReadOnlyCollection<string> inputPaths)
    {
        var output = Path.GetFullPath(outputDirectory);
        foreach (var inputPath in inputPaths) {
            var input = Path.GetFullPath(inputPath);
            if (IsWithin(output, input) || IsWithin(input, output))
                throw new InvalidDataException("Native profile output cannot overlap its input directories or files.");
        }
    }

    private static bool IsWithin(string candidate, string root)
    {
        var relative = Path.GetRelativePath(root, candidate);
        return relative == "." || (!Path.IsPathRooted(relative)
            && relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    private static int CompileDepths(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < args.Length; index += 2) {
            if (index + 1 >= args.Length
                || args[index] is not ("--base-directory" or "--geometry-directory"
                    or "--output-directory" or "--depth-seeds" or "--placement-policy"
                    or "--diagnostic-drop-item" or "--town-portal-route"
                    or "--town-loop-preview-directory" or "--town-portal-preview-directory")
                || string.IsNullOrWhiteSpace(args[index + 1])
                || !values.TryAdd(args[index], args[index + 1]))
                throw new ArgumentException(DepthUsage);
        }
        if (!values.TryGetValue("--base-directory", out var baseDirectory)
            || !values.TryGetValue("--geometry-directory", out var geometryDirectory)
            || !values.TryGetValue("--output-directory", out var outputDirectory)
            || !values.TryGetValue("--depth-seeds", out var seedText))
            throw new ArgumentException(DepthUsage);

        var seedParts = seedText.Split(',', StringSplitOptions.TrimEntries);
        if (seedParts.Length != 4
            || seedParts.Any(part => !uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            throw new ArgumentException("The --depth-seeds value must contain four unsigned 32-bit integers.");
        var seeds = seedParts
            .Select(part => uint.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture))
            .ToArray();
        var placementPolicy = CathedralDepthPlaytestPlacementPolicy.AuthoredDiagnostic;
        if (values.TryGetValue("--placement-policy", out var policyText))
            placementPolicy = policyText switch {
                "none" => CathedralDepthPlaytestPlacementPolicy.None,
                "authored-diagnostic" => CathedralDepthPlaytestPlacementPolicy.AuthoredDiagnostic,
                _ => throw new ArgumentException("The placement policy must be 'none' or 'authored-diagnostic'."),
            };
        if (values.ContainsKey("--diagnostic-drop-item")
            && placementPolicy != CathedralDepthPlaytestPlacementPolicy.AuthoredDiagnostic)
            throw new ArgumentException("--diagnostic-drop-item requires --placement-policy authored-diagnostic.");

        var townPortalRoute = values.GetValueOrDefault("--town-portal-route");
        var hasTownLoopDirectory = values.TryGetValue("--town-loop-preview-directory", out var townLoopDirectory);
        var hasTownPortalDirectory = values.TryGetValue("--town-portal-preview-directory", out var townPortalDirectory);
        if (townPortalRoute is null) {
            if (hasTownLoopDirectory || hasTownPortalDirectory)
                throw new ArgumentException(
                    "Town preview directories require --town-portal-route town-portal-preview.");
        } else if (townPortalRoute != CathedralDepthPlaytestCompiler.TownPortalRouteMarker
            || !hasTownLoopDirectory || !hasTownPortalDirectory) {
            throw new ArgumentException(
                "--town-portal-route town-portal-preview requires both explicit Town preview directories.");
        }

        var basePack = ContentPackLoader.LoadManifestDirectory(baseDirectory);
        var geometry = ContentPackLoader.LoadDirectory("explicit-cathedral-geometry", "1", geometryDirectory);
        var pieces = geometry.Tables.SingleOrDefault(table =>
                table.SourcePath == AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath)
            ?? throw new InvalidDataException("Missing explicit native_dun_piece_definitions.tsv.");
        var properties = geometry.Tables.SingleOrDefault(table =>
                table.SourcePath == AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath)
            ?? throw new InvalidDataException("Missing explicit native_dun_tile_properties.tsv.");
        var townLoopPreviewPack = townPortalRoute is null
            ? null
            : ContentPackLoader.LoadManifestDirectory(townLoopDirectory!);
        var townPortalPreviewPack = townPortalRoute is null
            ? null
            : ContentPackLoader.LoadManifestDirectory(townPortalDirectory!);
        var profile = CathedralDepthPlaytestCompiler.Compile(
            new CathedralDepthPlaytestCompilerOptions(
                basePack,
                outputDirectory,
                pieces.ToCanonicalTsv(),
                properties.ToCanonicalTsv(),
                seeds) {
                PlacementPolicy = placementPolicy,
                DiagnosticDropItemSymbol = values.GetValueOrDefault("--diagnostic-drop-item"),
                TownPortalRoute = townPortalRoute,
                TownLoopPreviewPack = townLoopPreviewPack,
                TownPortalPreviewPack = townPortalPreviewPack,
            });
        Console.WriteLine($"Compiled Cathedral depths 1-4 profile: {Path.GetFullPath(outputDirectory)}");
        Console.WriteLine($"Content manifest: {profile.ContentManifestHash}");
        Console.WriteLine("Native geometry; authored diagnostics are opt-in and make no native population claim.");
        return 0;
    }

    private static int CompileDoors(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var hasFlag = false;
        for (var index = 0; index < args.Length; index++)
        {
            if (args[index] == "--cathedral-doors")
            {
                if (hasFlag)
                    throw new ArgumentException(DoorUsage);
                hasFlag = true;
                continue;
            }
            if (index + 1 >= args.Length
                || args[index] is not ("--base-directory" or "--geometry-directory"
                    or "--output-directory" or "--depth-seeds" or "--placement-policy")
                || args[index + 1].StartsWith("--", StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(args[index + 1])
                || !values.TryAdd(args[index], args[index + 1]))
                throw new ArgumentException(DoorUsage);
            index++;
        }
        if (!hasFlag
            || !values.TryGetValue("--base-directory", out var baseDirectory)
            || !values.TryGetValue("--geometry-directory", out var geometryDirectory)
            || !values.TryGetValue("--output-directory", out var outputDirectory)
            || !values.TryGetValue("--depth-seeds", out var seedText))
            throw new ArgumentException(DoorUsage);

        var seedParts = seedText.Split(',', StringSplitOptions.TrimEntries);
        if (seedParts.Length != 4
            || seedParts.Any(part => !uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            throw new ArgumentException("The --depth-seeds value must contain four unsigned 32-bit integers.");
        var seeds = seedParts.Select(part => uint.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        var placementPolicy = CathedralDepthPlaytestPlacementPolicy.None;
        if (values.TryGetValue("--placement-policy", out var policyText))
            placementPolicy = policyText switch {
                "none" => CathedralDepthPlaytestPlacementPolicy.None,
                "authored-diagnostic" => CathedralDepthPlaytestPlacementPolicy.AuthoredDiagnostic,
                _ => throw new ArgumentException("The placement policy must be 'none' or 'authored-diagnostic'."),
            };

        var basePack = ContentPackLoader.LoadManifestDirectory(baseDirectory);
        var geometry = ContentPackLoader.LoadDirectory("explicit-cathedral-geometry", "1", geometryDirectory);
        var pieces = geometry.Tables.SingleOrDefault(table =>
                table.SourcePath == AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath)
            ?? throw new InvalidDataException("Missing explicit native_dun_piece_definitions.tsv.");
        var properties = geometry.Tables.SingleOrDefault(table =>
                table.SourcePath == AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath)
            ?? throw new InvalidDataException("Missing explicit native_dun_tile_properties.tsv.");
        var profile = CathedralDoorPlaytestCompiler.Compile(
            new CathedralDoorPlaytestCompilerOptions(
                basePack,
                outputDirectory,
                pieces.ToCanonicalTsv(),
                properties.ToCanonicalTsv(),
                seeds) {
                PlacementPolicy = placementPolicy,
            });
        Console.WriteLine($"Compiled Cathedral door profile: {Path.GetFullPath(outputDirectory)}");
        Console.WriteLine($"Content manifest: {profile.ContentManifestHash}");
        Console.WriteLine("Native geometry and mutable scanner doors; population, campaign, and art parity are not claimed.");
        return 0;
    }
}
