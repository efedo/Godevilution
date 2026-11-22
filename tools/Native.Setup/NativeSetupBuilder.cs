using System.Globalization;
using System.Text;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Tools.NativeObjectArt;
using Devilution.Tools.NativeMonsterArt;
using Devilution.Tools.NativeItemArt;
using Devilution.Tools.NativeMissileArt;
using Devilution.Tools.NativePlayerArt;
using Devilution.Tools.NativeSceneArt;
using Devilution.Tools.NativeTownerArt;
using Devilution.Tools.NativeUiArt;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools.Setup;

/** The published build the launcher reads from current.json. Pack paths are Godot res:// catalog paths. */
public sealed record NativeSetupState(
    int SchemaVersion,
    string Fingerprint,
    string Archive,
    string ProfileDirectory,
    string ContentManifestHash,
    string PlayerPack,
    string ScenePack,
    string TownerPack,
    string ObjectPack,
    string MonsterPack = "",
    string ItemPack = "",
    string MissilePack = "",
    string CavesMetadataFingerprint = "", string HellMetadataFingerprint = "", string UiPack = "", string AudioPack = "", string AudioPackId = "",
    string MoviePack = "", string MoviePackId = "", string CatacombsQuestFingerprint = "", string SetLevelFingerprint = "");

/**
 * Builds the all-class native profile (Town, Cathedral, and the Catacombs inputs) and
 * the client art packs from the player's archive once per fingerprint and publishes
 * them by writing current.json last.
 * Profiles live under the setup root; packs live in the ignored client asset
 * folders the launcher already stages. Older builds are removed after publish.
 */
public static partial class NativeSetupBuilder
{
    public const string StateFileName = "current.json";
    public const string BuildPrefix = "build-";
    public const string PackPrefix = "setup-";
    public const string ProfileDirectoryName = "all-classes";
    public const string ProfilePrefix = "profile-";

    // The seeds the qualified native class and Town profiles were proven with.
    private const string DepthSeeds = "2588,2588,1,4294967295";
    private const uint TownSeed = 2588;

    private static readonly (string Folder, string Catalog)[] PackFolders = [
        ("native-players", "native-player-catalog.json"),
        ("native-scenes", "native-scene-catalog.json"),
        ("native-towners", NativeTownerArtCompiler.CatalogFileName),
        ("native-objects", NativeObjectArtCompiler.CatalogFileName),
        ("native-monsters", NativeMonsterArtCompiler.CatalogFileName),
        ("native-items", NativeItemArtCompiler.CatalogFileName),
        ("native-missiles", NativeMissileArtCompiler.CatalogFileName),
        ("native-ui", NativeUiCatalogFormat.FileName),
        (NativeAudioCatalogFormat.Folder, NativeAudioCatalogFormat.FileName),
        (NativeMovieCatalogFormat.Folder, NativeMovieCatalogFormat.FileName),
    ];

    private const int AudioPackIndex = 8;
    private const int MoviePackIndex = 9;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string ClientAssetsDirectory(string repositoryRoot)
        => Path.Combine(repositoryRoot, "godot-client", "Devilution.Client", "assets");

    /** The published state when it matches the fingerprint and every output still exists. */
    public static NativeSetupState? TryReuse(string setupRoot, string repositoryRoot, string fingerprint)
    {
        var marker = Path.Combine(setupRoot, StateFileName);
        var artLockPath = ArtPublicationLockPath(repositoryRoot);
        var hasSharedArt = Directory.Exists(Path.GetDirectoryName(artLockPath));
        if (hasSharedArt && File.Exists(marker)) {
            using var artLock = NativeSetupProfilePublication.LockFile(artLockPath);
            RegisterArtCurrentMarker(repositoryRoot, marker);
        }
        var state = ReadReusableState(setupRoot, repositoryRoot, fingerprint);
        if (state is not null && hasSharedArt) {
            using var artLock = NativeSetupProfilePublication.LockFile(artLockPath);
            RemoveUnreferencedArt(repositoryRoot);
        }
        return state;
    }

    private static NativeSetupState? ReadReusableState(string setupRoot, string repositoryRoot, string fingerprint)
    {
        using var publication = NativeSetupProfilePublication.LockForReuse(setupRoot);
        var path = Path.Combine(setupRoot, StateFileName);
        if (!File.Exists(path))
            return null;
        NativeSetupState? state;
        try {
            state = JsonSerializer.Deserialize<NativeSetupState>(File.ReadAllText(path), Json);
        } catch (JsonException) {
            return null;
        }
        if (state is null || state.SchemaVersion != NativeSetupFingerprint.SchemaVersion || state.Fingerprint != fingerprint
            || string.IsNullOrEmpty(state.ProfileDirectory)
            || !File.Exists(Path.Combine(state.ProfileDirectory, TownProfileFileName))
            || new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry", "native_catacombs_population" }
                .Any(name => !File.Exists(Path.Combine(state.ProfileDirectory, name, "content-pack.json"))))
            return null;
        string[] packs = [state.PlayerPack, state.ScenePack, state.TownerPack, state.ObjectPack,
            state.MonsterPack, state.ItemPack, state.MissilePack, state.UiPack, state.AudioPack, state.MoviePack];
        if (packs.Any(string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(state.AudioPackId)
            || string.IsNullOrWhiteSpace(state.MoviePackId)) return null;
        try {
            var questPack = ContentPackLoader.LoadManifestDirectory(Path.Combine(state.ProfileDirectory,
                AuthoritativeCathedralQuestPieces.SidecarDirectory));
            _ = AuthoritativeCathedralQuestPieces.CreatePack(path => questPack.Assets
                .Single(asset => asset.SourcePath == "cathedral_quests/" + path).Contents.ToArray(),
                questPack.Tables.Single(table => table.SourcePath == AuthoritativeCathedralQuestPieces.SpeechTable), includeCaves: true);
            if (questPack.Id != AuthoritativeCathedralQuestPieces.PackId) return null;
            _ = AuthoritativeHellQuestSpeech.Read(questPack.Tables.Single(table => table.SourcePath == NativeCampaignContent.HellSpeechTable));
            if (string.IsNullOrEmpty(state.CavesMetadataFingerprint)
                || CavesPopulationMetadataCompiler.LoadProfileDirectory(state.ProfileDirectory).Fingerprint != state.CavesMetadataFingerprint
                || string.IsNullOrEmpty(state.HellMetadataFingerprint)
                || HellPopulationMetadataCompiler.LoadProfileDirectory(state.ProfileDirectory).Fingerprint != state.HellMetadataFingerprint) return null;
            if (string.IsNullOrEmpty(state.CatacombsQuestFingerprint)
                || AuthoritativeCatacombsQuestAssets.LoadDirectory(Path.Combine(state.ProfileDirectory,
                    AuthoritativeCatacombsQuestAssets.DirectoryName)).Fingerprint != state.CatacombsQuestFingerprint)
                return null;
            if (string.IsNullOrEmpty(state.SetLevelFingerprint))
                return null;
            var setLevels = AuthoritativeSetLevelAssets.LoadDirectory(Path.Combine(state.ProfileDirectory,
                AuthoritativeSetLevelAssets.DirectoryName));
            if (setLevels.Fingerprint != state.SetLevelFingerprint || setLevels.BetrayerTiming is null)
                return null;
            ValidateSetLevelPalettes(ResourceToFile(repositoryRoot, state.UiPack));
            for (var i = 0; i < AudioPackIndex; i++)
                ValidateArtPack(repositoryRoot, PackFolders[i].Folder, ResourceToFile(repositoryRoot, packs[i]));
            ValidateAudioPack(repositoryRoot, ResourceToFile(repositoryRoot, state.AudioPack), state.AudioPackId);
            ValidateMoviePack(ResourceToFile(repositoryRoot, state.MoviePack), state.MoviePackId);
        } catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or OverflowException or JsonException or FormatException or InvalidOperationException or KeyNotFoundException) {
            return null;
        }
        return state;
    }

    public const string TownProfileFileName = CathedralNativeTownPlaytestCompiler.AllClassProfileFileName;

    public static NativeSetupState Build(string setupRoot, string repositoryRoot, string archivePath, string fingerprint, TextWriter log)
    {
        var key = fingerprint[..16];
        var assets = Path.Combine(repositoryRoot, "assets");
        var staging = Path.Combine(setupRoot, $".{BuildPrefix}{key}.staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(setupRoot);
        try {
            using var archive = MpqArchive.Open(archivePath);
            log.WriteLine("Exporting native profile sources from the archive...");
            var sources = NativeSourceExport.Write(archive, assets, Path.Combine(staging, "sources"));
            var metadataDirectory = Path.Combine(staging, "metadata");
            CathedralPopulationMetadataCompiler.CompileDirectory(sources.MetadataDirectory, metadataDirectory);
            var cavesDirectory = Path.Combine(staging, "caves-metadata");
            var caves = CavesPopulationMetadataCompiler.CompileDirectory(sources.CavesMetadataDirectory, cavesDirectory);
            var hellDirectory = Path.Combine(staging, "hell-metadata");
            var hell = HellPopulationMetadataCompiler.CompileDirectory(sources.HellMetadataDirectory, hellDirectory);
            log.WriteLine("Compiled detached L13-L16 Hell geometry, palettes and set dungeons (play remains unavailable).");
            log.WriteLine("Compiled detached L9-L12 Caves geometry, automap, palettes and population inputs (play remains unavailable).");
            log.WriteLine("Compiling the native Warrior, Rogue and Sorcerer profile...");
            var classDirectory = Path.Combine(staging, "all-classes-progression");
            CompileClassProfile(repositoryRoot, sources, metadataDirectory, classDirectory);
            var townDirectory = Path.Combine(staging, ProfileDirectoryName);
            CathedralNativeTownPlaytestCompiler.Compile(new(classDirectory, sources.TownSourceDirectory,
                Path.Combine(assets, "txtdata", "towners", "towners.tsv"), townDirectory, TownSeed) {
                    AllClasses = true, CatacombsMetadataDirectory = sources.CatacombsMetadataDirectory, CavesMetadataDirectory = cavesDirectory, HellMetadataDirectory = hellDirectory,
                });
            var catacombsQuestFingerprint = ExportCatacombsQuestAssets(archive, townDirectory);
            var setLevelFingerprint = ExportSetLevels(archive, assets, townDirectory);
            Directory.Delete(classDirectory, recursive: true);
            WriteCathedralQuestPack(townDirectory, archive);
            string[] townProfiles = [townDirectory];

            return PublishArtPacks(setupRoot, repositoryRoot, fingerprint, packs => {
                var source = new NativeArchiveSource(archive, assets);
                log.WriteLine("Importing player, scene, resident, object, monster, item and missile art...");
                var profileSet = NativePlayerArtProfiles.LoadDirectories(townProfiles);
                NativePlayerArtCompiler.Import(new(string.Empty, Path.Combine(assets, "txtdata"), Path.Combine(repositoryRoot, "server", "content", "base"),
                    packs[0], "levels/towndata/town.pal", "levels/l1data/l1_1.pal", profileSet.ContentManifestHashes, profileSet.LevelBindings, source));
                NativeSceneArtCompiler.Import(new(string.Empty, packs[1], "levels/towndata/town.pal", "levels/l1data/l1_1.pal", townProfiles, source));
                NativeTownerArtCompiler.Import(new(string.Empty, Path.Combine(assets, "txtdata"), townProfiles, packs[2], source) {
                    IncludeWoundedTownsman = true,
                });
                NativeObjectArtCompiler.Import(new(string.Empty, Path.Combine(assets, "txtdata"), townProfiles, packs[3], source));

                NativeMonsterArtCompiler.Import(new(string.Empty, Path.Combine(assets, "txtdata"), townProfiles, packs[4], source));

                NativeItemArtCompiler.Import(new(string.Empty, Path.Combine(repositoryRoot, "legacy-native", "game", "items", "items.cpp"),
                    Path.Combine(assets, "data", "inv", "objcurs-widths.txt"), townProfiles, packs[5], source));

                var statusArchivePath = NativeMissileArtCompiler.FindPlayerStatusArchive(archivePath);
                using var statusArchive = statusArchivePath is null ? null : MpqArchive.Open(statusArchivePath);
                NativeMissileArtCompiler.Import(new(string.Empty, Path.Combine(assets, "txtdata"), townProfiles, packs[6], source,
                    Path.Combine(repositoryRoot, "server", "content", "base", "monster_missiles.tsv"),
                    statusArchive is null ? null : new NativeArchiveSource(statusArchive)));

                var ui = NativeUiArtCompiler.Import(new(assets, packs[7], source,
                    statusArchive is null ? null : new NativeArchiveSource(statusArchive)) { IncludeSetLevelPalettes = true });
                log.WriteLine($"Imported native UI art: {ui.Sheets} sheets, {ui.Palettes} palettes, {ui.FontPages} font pages.");

                BuildAudioPack(repositoryRoot, packs[AudioPackIndex], archivePath, source, townProfiles, log);
                var movies = NativeMovieCompiler.Build(packs[MoviePackIndex], new NativeArchiveSource(archive));
                log.WriteLine($"Converted {movies.Movies.Count} native movies and {movies.Movies.Count(movie => movie.Audio is not null)} PCM tracks.");
            }, packs => {
                var profileDirectory = PublishProfile(setupRoot, townDirectory);
                using var profile = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(profileDirectory, TownProfileFileName)));
                return new NativeSetupState(NativeSetupFingerprint.SchemaVersion, fingerprint, archivePath, profileDirectory,
                    profile.RootElement.GetProperty("contentManifestHash").GetString()!,
                    FileToResource(repositoryRoot, packs[0], PackFolders[0].Catalog),
                    FileToResource(repositoryRoot, packs[1], PackFolders[1].Catalog),
                    FileToResource(repositoryRoot, packs[2], PackFolders[2].Catalog),
                    FileToResource(repositoryRoot, packs[3], PackFolders[3].Catalog),
                    FileToResource(repositoryRoot, packs[4], PackFolders[4].Catalog),
                    FileToResource(repositoryRoot, packs[5], PackFolders[5].Catalog),
                    FileToResource(repositoryRoot, packs[6], PackFolders[6].Catalog), caves.Fingerprint, hell.Fingerprint,
                    FileToResource(repositoryRoot, packs[7], PackFolders[7].Catalog),
                    FileToResource(repositoryRoot, packs[AudioPackIndex], PackFolders[AudioPackIndex].Catalog),
                    MoviePack: FileToResource(repositoryRoot, packs[MoviePackIndex], PackFolders[MoviePackIndex].Catalog),
                    CatacombsQuestFingerprint: catacombsQuestFingerprint, SetLevelFingerprint: setLevelFingerprint);
            });
        } finally {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    /** Each repair owns a new generation; current.json only names fully validated, promoted packs. */
    internal static NativeSetupState PublishArtPacks(string setupRoot, string repositoryRoot, string fingerprint,
        Action<string[]> import, Func<string[], NativeSetupState> createState, Action? beforeSwitch = null)
    {
        var generation = $"{PackPrefix}{fingerprint[..16]}-{Guid.NewGuid():N}";
        var packs = PackFolders.Select(pack => Path.Combine(ClientAssetsDirectory(repositoryRoot), pack.Folder, generation)).ToArray();
        var staging = packs.Select(path => Path.Combine(Path.GetDirectoryName(path)!, "." + generation)).ToArray();
        var statePath = Path.Combine(setupRoot, StateFileName);
        var pending = statePath + "." + generation + ".tmp";
        var published = false;
        using var buildLease = LeaseArtBuild(repositoryRoot, generation);
        try {
            import(staging);
            for (var i = 0; i < AudioPackIndex; i++)
                ValidateArtPack(repositoryRoot, PackFolders[i].Folder, Path.Combine(staging[i], PackFolders[i].Catalog));
            var audioPackId = ValidateAudioPack(repositoryRoot, Path.Combine(staging[AudioPackIndex], PackFolders[AudioPackIndex].Catalog));
            var moviePackId = ValidateMoviePack(Path.Combine(staging[MoviePackIndex], PackFolders[MoviePackIndex].Catalog));
            using var artPublication = NativeSetupProfilePublication.LockFile(ArtPublicationLockPath(repositoryRoot));
            using var publication = NativeSetupProfilePublication.LockForReuse(setupRoot);
            var state = createState(packs) with { AudioPackId = audioPackId, MoviePackId = moviePackId };
            for (var i = 0; i < packs.Length; i++)
                Directory.Move(staging[i], packs[i]);
            // Promotion can be interrupted here. Readers still see the previous generation.
            beforeSwitch?.Invoke();
            using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                stream.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(state, Json).Replace("\n", "\r\n", StringComparison.Ordinal)));
                stream.Flush(flushToDisk: true);
            }
            RegisterArtCurrentMarker(repositoryRoot, statePath);
            File.Move(pending, statePath, overwrite: true);
            published = true;
            RemoveUnreferencedArt(repositoryRoot);
            RemoveOtherProfiles(setupRoot, state.ProfileDirectory);
            return state;
        } finally {
            File.Delete(pending);
            foreach (var path in published ? staging : staging.Concat(packs))
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
    }

    private static void ValidateArtPack(string repositoryRoot, string folder, string catalogPath)
    {
        switch (folder) {
        case "native-ui":
            ValidateUiPack(repositoryRoot, Path.GetDirectoryName(catalogPath)!, Path.GetFileName(catalogPath));
            break;
        default:
            NativeSetupWorldArtPreflight.Validate(folder, catalogPath);
            break;
        }
    }

    private static void ValidateUiPack(string repositoryRoot, string directory, string catalogName)
    {
        if (!File.Exists(Path.Combine(directory, ".gdignore")))
            throw new InvalidDataException("The native UI pack is missing its raw atlas import marker.");
        var pack = NativeUiPack.OpenDirectory(directory, catalogName);
        NativeUiArtCompiler.ValidateInventory(pack.Catalog, Path.Combine(repositoryRoot, "assets"));
        pack.Preflight();
    }

    /** Compiled packs publish as a recoverable transaction; session storage stays at its original path. */
    private static string PublishProfile(string setupRoot, string builtProfile)
        => NativeSetupProfilePublication.PublishLocked(Path.GetFullPath(setupRoot), builtProfile);

    /** The --native-cathedral-depth-progression path of Cathedral.Playtest, starting every base-game class. */
    private static string ValidateMoviePack(string catalog, string? expected = null)
    {
        if (!File.Exists(Path.Combine(Path.GetDirectoryName(catalog)!, ".gdignore")))
            throw new InvalidDataException("The native movie pack is missing its raw media import marker.");
        var pack = NativeMoviePack.Open(catalog);
        if (expected is not null && pack.Data.PackId != expected)
            throw new InvalidDataException("Native movie pack identity disagrees with current.json.");
        pack.Preflight();
        return pack.Data.PackId;
    }

    private static void WriteCathedralQuestPack(string profile, MpqArchive archive)
    {
        var gharbad = SpeechTicks(@"sfx\monsters\garbud04.wav");
        var snotspill = SpeechTicks(@"sfx\monsters\snot03.wav");
        var speech = TsvTable.Parse(AuthoritativeCathedralQuestPieces.SpeechTable,
            FormattableString.Invariant($"gharbad_ticks\tsnotspill_ticks\n{gharbad}\t{snotspill}\n"));
        var hellSpeech = TsvTable.Parse(NativeCampaignContent.HellSpeechTable,
            FormattableString.Invariant($"warlord_ticks\tlachdanan_ticks\n{SpeechTicks(@"sfx\monsters\warlrd01.wav")}\t{SpeechTicks(@"sfx\monsters\lach03.wav")}\n"));
        WriteCathedralQuestPack(profile, path => archive.ReadFile(path.Replace('/', '\\')), speech, includeCaves: true, hellSpeech);

        int SpeechTicks(string path)
        {
            using var stream = new MemoryStream(archive.ReadFile(path));
            var format = Devilution.Client.PresentationAssets.NativeWaveReader.ReadHeader(stream).Format;
            return checked((format.Frames * 20 + format.SampleRate - 1) / format.SampleRate);
        }
    }

    internal static void WriteCathedralQuestPack(string profile, Func<string, byte[]> read, TsvTable speech,
        bool includeCaves = false, TsvTable? hellSpeech = null)
    {
        var pack = AuthoritativeCathedralQuestPieces.CreatePack(read, speech, includeCaves);
        if (hellSpeech is not null)
            _ = AuthoritativeHellQuestSpeech.Read(hellSpeech);
        var root = Path.Combine(profile, AuthoritativeCathedralQuestPieces.SidecarDirectory);
        Directory.CreateDirectory(root);
        foreach (var asset in pack.Assets) {
            var path = Path.Combine(root, asset.SourcePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, asset.Contents.ToArray());
        }
        WriteTable(speech);
        if (hellSpeech is not null) WriteTable(hellSpeech);

        void WriteTable(TsvTable table)
        {
            var path = Path.Combine(root, table.SourcePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, table.ToCanonicalTsv().Replace("\n", "\r\n", StringComparison.Ordinal));
        }
        File.WriteAllText(Path.Combine(root, ContentPackLoader.ManifestFileName),
            JsonSerializer.Serialize(new { formatVersion = 1, id = pack.Id, version = pack.Version }, Json));
    }

    private static void CompileClassProfile(string repositoryRoot, NativeSourceExportLayout sources, string metadataDirectory,
        string outputDirectory)
    {
        var basePack = ContentPackLoader.LoadManifestDirectory(Path.Combine(repositoryRoot, "server", "content", "base"));
        var metadata = AuthoritativeCathedralPopulationMetadata.Load(ContentPackLoader.LoadManifestDirectory(metadataDirectory));
        var runtime = AuthoritativeCathedralMonsterRuntimeCatalog.LoadTable(TsvTable.Parse(
            AuthoritativeCathedralMonsterRuntimeCatalog.TableName, File.ReadAllText(sources.MonsterRuntimeTable)));
        var footprints = TsvTable.Parse(NativeSourceFootprintExport.TableName, File.ReadAllText(sources.InventoryFootprintTable));
        var geometry = ContentPackLoader.LoadDirectory("explicit-cathedral-geometry", "1", sources.GeometryDirectory);
        string Table(string name) => geometry.Tables.Single(table => table.SourcePath == name).ToCanonicalTsv();
        var seeds = DepthSeeds.Split(',').Select(seed => uint.Parse(seed, CultureInfo.InvariantCulture)).ToArray();
        CathedralNativePopulationPlaytestCompiler.CompileAllClassProgression(new(basePack, metadata, runtime, footprints, outputDirectory,
            Table(AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath),
            Table(AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath), seeds));
    }

    // All setup roots use the same art lock, stored in an ignored private pack directory.
    internal static string ArtPublicationLockPath(string repositoryRoot)
        => Path.Combine(ClientAssetsDirectory(repositoryRoot), "native-scenes", NativeArtLease.LockName);

    private static void RemoveOtherProfiles(string setupRoot, string currentProfile)
    {
        foreach (var directory in Directory.EnumerateDirectories(setupRoot, BuildPrefix + "*"))
            Directory.Delete(directory, recursive: true);
        foreach (var directory in Directory.EnumerateDirectories(setupRoot, ProfilePrefix + "*"))
            if (!string.Equals(Path.GetFullPath(directory), Path.GetFullPath(currentProfile), StringComparison.OrdinalIgnoreCase)
                && !(Directory.Exists(Path.Combine(directory, "sessions"))
                    && Directory.EnumerateFileSystemEntries(Path.Combine(directory, "sessions")).Any()))
                Directory.Delete(directory, recursive: true);
    }

    public static string FileToResource(string repositoryRoot, string packDirectory, string catalog)
        => "res://" + Path.GetRelativePath(Path.Combine(repositoryRoot, "godot-client", "Devilution.Client"),
            Path.Combine(packDirectory, catalog)).Replace('\\', '/');

    public static string ResourceToFile(string repositoryRoot, string resource)
        => Path.Combine(repositoryRoot, "godot-client", "Devilution.Client",
            resource.StartsWith("res://", StringComparison.Ordinal) ? resource["res://".Length..] : resource);
}
