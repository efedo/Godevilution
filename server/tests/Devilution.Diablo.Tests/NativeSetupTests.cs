using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Setup;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** First-run native setup: archive discovery order, fingerprint inputs and build reuse. */
public sealed class NativeSetupTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("native-setup-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static NativeArchiveDiscovery.Environment Environment(string? explicitPath = null, string? configured = null,
        string? environment = null, string? applicationData = null, string[]? gog = null, string[]? known = null)
        => new(explicitPath, configured, environment, applicationData, gog ?? [], known ?? []);

    [Fact]
    public void CandidatesFollowExplicitConfiguredEnvironmentThenNativeSearchOrder()
    {
        var candidates = NativeArchiveDiscovery.Candidates(Environment("x.mpq", "c.mpq", "e.mpq",
            Path.Combine("app"), [Path.Combine("gog")], [Path.Combine("known")]));
        Assert.Equal([
            NativeArchiveOrigin.Explicit, NativeArchiveOrigin.Configured, NativeArchiveOrigin.Environment,
            NativeArchiveOrigin.PreferencePath, NativeArchiveOrigin.PreferencePath,
            NativeArchiveOrigin.GogRegistry, NativeArchiveOrigin.GogRegistry,
            NativeArchiveOrigin.KnownInstall, NativeArchiveOrigin.KnownInstall,
        ], candidates.Select(candidate => candidate.Origin));
        Assert.Equal(Path.Combine("app", "diasurgical", "devilution", "DIABDAT.MPQ"), candidates[3].Path);
        Assert.Equal(Path.Combine("gog", "DIABDAT.MPQ"), candidates[5].Path);
        Assert.Empty(NativeArchiveDiscovery.Candidates(Environment(" ", null, "")));
    }

    [Fact]
    public void FindReturnsTheFirstUsableArchiveAndRefusesABadExplicitOne()
    {
        var gog = Directory.CreateDirectory(Path.Combine(root, "gog")).FullName;
        var known = Directory.CreateDirectory(Path.Combine(root, "known")).FullName;
        File.WriteAllText(Path.Combine(gog, "DIABDAT.MPQ"), "unusable");
        File.WriteAllText(Path.Combine(known, "DIABDAT.MPQ"), "usable");
        bool Usable(string path) => File.ReadAllText(path) == "usable";

        var found = NativeArchiveDiscovery.Find(Environment(configured: Path.Combine(root, "missing.mpq"), gog: [gog], known: [known]), Usable);
        Assert.Equal((Path.Combine(known, "DIABDAT.MPQ"), NativeArchiveOrigin.KnownInstall), (found!.Path, found.Origin));
        Assert.Null(NativeArchiveDiscovery.Find(Environment(gog: [gog]), Usable));
        Assert.Throws<FileNotFoundException>(() => NativeArchiveDiscovery.Find(Environment(Path.Combine(gog, "DIABDAT.MPQ"), known: [known]), Usable));
        Assert.False(NativeArchiveDiscovery.IsUsableArchive(Path.Combine(gog, "DIABDAT.MPQ")));
    }

    [Fact]
    public void FingerprintTracksInputsArchiveIdentityAndIgnoresBuildOutput()
    {
        var repository = FakeRepository();
        var archive = Path.Combine(root, "DIABDAT.MPQ");
        File.WriteAllText(archive, "archive");
        var baseline = NativeSetupFingerprint.Compute(repository, archive);
        Assert.Equal(baseline, NativeSetupFingerprint.Compute(repository, archive));

        Directory.CreateDirectory(Path.Combine(repository, "tools", "Native.Setup", "bin"));
        File.WriteAllText(Path.Combine(repository, "tools", "Native.Setup", "bin", "out.dll"), "build output");
        Assert.Equal(baseline, NativeSetupFingerprint.Compute(repository, archive));

        File.WriteAllText(Path.Combine(repository, "assets", "txtdata", "table.tsv"), "changed");
        var changedInput = NativeSetupFingerprint.Compute(repository, archive);
        Assert.NotEqual(baseline, changedInput);

        File.WriteAllText(Path.Combine(repository, "server", "src", "Devilution.Diablo", "Schema.cs"), "// new schema");
        Assert.NotEqual(changedInput, NativeSetupFingerprint.Compute(repository, archive));

        Assert.Null(Devilution.Tools.NativeMissileArt.NativeMissileArtCompiler.FindPlayerStatusArchive(archive));
        var beforeStatusArchive = NativeSetupFingerprint.Compute(repository, archive);
        var status = Path.Combine(root, "hellfire", "hellfire.mpq");
        Directory.CreateDirectory(Path.GetDirectoryName(status)!); File.WriteAllText(status, "synthetic archive identity");
        Assert.Equal(status, Devilution.Tools.NativeMissileArt.NativeMissileArtCompiler.FindPlayerStatusArchive(archive));
        Assert.NotEqual(beforeStatusArchive, NativeSetupFingerprint.Compute(repository, archive));
        var beforeStatusChange = NativeSetupFingerprint.Compute(repository, archive); File.AppendAllText(status, " changed");
        Assert.NotEqual(beforeStatusChange, NativeSetupFingerprint.Compute(repository, archive));
        var beforeReflect = NativeSetupFingerprint.Compute(repository, archive);
        var reflect = Path.Combine(repository, "assets", "missiles", "reflect.cl2");
        Directory.CreateDirectory(Path.GetDirectoryName(reflect)!); File.WriteAllText(reflect, "synthetic licensed art override");
        Assert.NotEqual(beforeReflect, NativeSetupFingerprint.Compute(repository, archive));
        var beforePicking = NativeSetupFingerprint.Compute(repository, archive);
        File.WriteAllText(Path.Combine(repository, "godot-client", "Devilution.Client", "PresentationAssets", "NativeTownerPickingData.cs"), "// changed picking metadata");
        Assert.NotEqual(beforePicking, NativeSetupFingerprint.Compute(repository, archive));

        var beforeMonsterImporter = NativeSetupFingerprint.Compute(repository, archive);
        File.WriteAllText(Path.Combine(repository, "tools", "Native.MonsterArt", "Importer.cs"), "// changed monster importer");
        Assert.NotEqual(beforeMonsterImporter, NativeSetupFingerprint.Compute(repository, archive));
        var beforeMonsterFormat = NativeSetupFingerprint.Compute(repository, archive);
        File.WriteAllText(Path.Combine(repository, "godot-client", "Devilution.Client", "PresentationAssets", "NativeMonsterCatalogData.cs"), "// changed monster catalog");
        Assert.NotEqual(beforeMonsterFormat, NativeSetupFingerprint.Compute(repository, archive));

        var beforeUi = NativeSetupFingerprint.Compute(repository, archive);
        File.WriteAllText(Path.Combine(repository, "tools", "Native.UiArt", "Importer.cs"), "// changed UI decoder");
        Assert.NotEqual(beforeUi, NativeSetupFingerprint.Compute(repository, archive));
        var beforeOverlay = NativeSetupFingerprint.Compute(repository, archive);
        var overlayFolder = Path.Combine(repository, "assets", "ctrlpan");
        Directory.CreateDirectory(overlayFolder);
        File.WriteAllText(Path.Combine(overlayFolder, "optional.clx"), "synthetic UI overlay");
        Assert.NotEqual(beforeOverlay, NativeSetupFingerprint.Compute(repository, archive));

        var beforeAudio = NativeSetupFingerprint.Compute(repository, archive);
        File.WriteAllText(Path.Combine(repository, "tools", "Native.Audio", "Importer.cs"), "// changed audio decoder");
        Assert.NotEqual(beforeAudio, NativeSetupFingerprint.Compute(repository, archive));
        var beforeTracks = NativeSetupFingerprint.Compute(repository, archive);
        var tracks = Path.Combine(root, "hellfire", "hfmusic.mpq");
        File.WriteAllText(tracks, "synthetic soundtrack archive identity");
        Assert.NotEqual(beforeTracks, NativeSetupFingerprint.Compute(repository, archive));
        var beforeTrackChange = NativeSetupFingerprint.Compute(repository, archive);
        File.AppendAllText(tracks, "changed");
        Assert.NotEqual(beforeTrackChange, NativeSetupFingerprint.Compute(repository, archive));

        var beforePalette = NativeSetupFingerprint.Compute(repository, archive);
        var palette = Path.Combine(repository, "assets", "levels", "l1data", "l1_1.pal");
        Directory.CreateDirectory(Path.GetDirectoryName(palette)!);
        File.WriteAllBytes(palette, new byte[768]);
        Assert.NotEqual(beforePalette, NativeSetupFingerprint.Compute(repository, archive));

        var beforeArchive = NativeSetupFingerprint.Compute(repository, archive);
        File.WriteAllText(archive, "archive, patched");
        Assert.NotEqual(beforeArchive, NativeSetupFingerprint.Compute(repository, archive));

        File.Delete(Path.Combine(repository, "assets", "levels", "towndata", "automap.dun"));
        Assert.Throws<FileNotFoundException>(() => NativeSetupFingerprint.Compute(repository, archive));
    }

    [Fact]
    public void ReuseRequiresTheSameFingerprintAndEveryPublishedOutput()
    {
        var repository = FakeRepository();
        var setup = Directory.CreateDirectory(Path.Combine(root, "setup")).FullName;
        var profile = Directory.CreateDirectory(Path.Combine(setup, "profile-0123456789abcdef")).FullName;
        File.WriteAllText(Path.Combine(profile, NativeSetupBuilder.TownProfileFileName), "{}");
        foreach (var name in new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry", "native_catacombs_population" }) {
            var directory = Directory.CreateDirectory(Path.Combine(profile, name)).FullName;
            File.WriteAllText(Path.Combine(directory, "content-pack.json"), "{}");
        }
        CavesMetadataTestFixture.WriteSidecar(profile);
        HellMetadataTestFixture.WriteSidecar(profile);
        NativeCampaignCathedralTests.WriteQuestPack(profile);
        var catacombsQuests = NativeCampaignCatacombsTests.WriteSyntheticMaps(profile);
        var setLevels = NativeCampaignSetLevelsTests.WriteSetLevelAssets(profile, includeBetrayer: true);
        var packs = NativeSetupWorldArtFixture.Folders.Select((folder, i) => {
            var directory = Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), folder, "setup-0123456789abcdef");
            NativeSetupWorldArtFixture.Write(directory, i);
            return NativeSetupBuilder.FileToResource(repository, directory, "catalog.json");
        }).ToArray();
        Assert.Equal("res://assets/native-players/setup-0123456789abcdef/catalog.json", packs[0]);
        var fingerprint = new string('a', 64);
        var audioFixture = NativeSetupAudioFixture.Write(repository);
        var movieFixture = NativeSetupMovieFixture.Write(repository);
        var state = new NativeSetupState(NativeSetupFingerprint.SchemaVersion, fingerprint, "DIABDAT.MPQ",
            profile, new string('b', 64), packs[0], packs[1], packs[2], packs[3], packs[4], packs[5], packs[6], CavesMetadataTestFixture.Metadata.Fingerprint, HellMetadataTestFixture.Metadata.Fingerprint, NativeSetupUiFixture.Write(repository), audioFixture.Resource, audioFixture.PackId, movieFixture.Resource, movieFixture.PackId, catacombsQuests, setLevels);
        var statePath = Path.Combine(setup, NativeSetupBuilder.StateFileName);

        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Equal(profile, NativeSetupBuilder.TryReuse(setup, repository, fingerprint)!.ProfileDirectory);
        var betrayerTiming = Path.Combine(profile, AuthoritativeSetLevelAssets.DirectoryName, NativeBetrayerTiming.FileName);
        File.Delete(betrayerTiming);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        Assert.Equal(setLevels, NativeCampaignSetLevelsTests.WriteSetLevelAssets(profile, includeBetrayer: true));
        var setMap = Path.Combine(profile, AuthoritativeSetLevelAssets.DirectoryName, "foulwatr.dun");
        File.Delete(setMap);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        Assert.Equal(setLevels, NativeCampaignSetLevelsTests.WriteSetLevelAssets(profile, includeBetrayer: true));
        File.WriteAllBytes(setMap, [0, 0, 0, 0]);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeCampaignSetLevelsTests.WriteSetLevelAssets(profile, includeBetrayer: true);
        NativeSetupUiFixture.Write(repository, missing: "levels/l3data/l3pwater.pal");
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeSetupUiFixture.Write(repository);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var questRoot = Path.Combine(profile, Devilution.Diablo.AuthoritativeCathedralQuestPieces.SidecarDirectory);
        File.Delete(Path.Combine(questRoot, Devilution.Diablo.AuthoritativeCathedralQuestPieces.SpeechTable));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeCampaignCathedralTests.WriteQuestPack(profile);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var questMap = Path.Combine(profile, AuthoritativeCatacombsQuestAssets.DirectoryName, "blind1.dun");
        File.Delete(questMap);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeCampaignCatacombsTests.WriteSyntheticMaps(profile);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.Delete(Path.Combine(questRoot, Devilution.Data.NativeCampaignContent.AnvilAsset));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeCampaignCathedralTests.WriteQuestPack(profile);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.Delete(Path.Combine(questRoot, Devilution.Data.NativeCampaignContent.HellSpeechTable));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeCampaignCathedralTests.WriteQuestPack(profile);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var town = Path.GetDirectoryName(NativeSetupBuilder.ResourceToFile(repository, state.TownerPack))!;
        NativeSetupWorldArtFixture.WriteTownCatalog(town, "catalog.json", includeWounded: false);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeSetupWorldArtFixture.WriteTownCatalog(town, "catalog.json", includeWounded: true);
        Assert.Equal(profile, NativeSetupBuilder.TryReuse(setup, repository, fingerprint)!.ProfileDirectory);
        var movie = NativeSetupBuilder.ResourceToFile(repository, movieFixture.Resource);
        var movieDirectory = Path.GetDirectoryName(movie)!;
        File.Delete(Path.Combine(movieDirectory, ".gdignore"));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllBytes(Path.Combine(movieDirectory, ".gdignore"), []);
        Assert.Equal(movieFixture.PackId, NativeSetupBuilder.TryReuse(setup, repository, fingerprint)!.MoviePackId);
        File.Delete(Path.Combine(movieDirectory, "diablo1.wav"));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeSetupMovieFixture.Write(repository);
        Assert.Equal(movieFixture.PackId, NativeSetupBuilder.TryReuse(setup, repository, fingerprint)!.MoviePackId);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, new string('c', 64)));
        foreach (var oldSchema in Enumerable.Range(1, NativeSetupFingerprint.SchemaVersion - 1)) {
            File.WriteAllText(statePath, JsonSerializer.Serialize(state with { SchemaVersion = oldSchema }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        }
        File.WriteAllText(statePath, JsonSerializer.Serialize(state with { MonsterPack = "" }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state with { ItemPack = "" }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        var sibling = Path.Combine(Path.GetDirectoryName(NativeSetupBuilder.ResourceToFile(repository, packs[3]))!,
            Devilution.Tools.NativeObjectArt.NativeObjectArtCompiler.CatacombsCatalogFileName);
        File.Delete(sibling); Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeSetupWorldArtFixture.Write(Path.GetDirectoryName(sibling)!, 3); Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var item = NativeSetupBuilder.ResourceToFile(repository, packs[5]); File.Delete(item);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint)); NativeSetupWorldArtFixture.Write(Path.GetDirectoryName(item)!, 5);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state with { MissilePack = "" }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        var missile = NativeSetupBuilder.ResourceToFile(repository, packs[6]); File.Delete(missile);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint)); NativeSetupWorldArtFixture.Write(Path.GetDirectoryName(missile)!, 6);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var monster = NativeSetupBuilder.ResourceToFile(repository, packs[4]);
        File.Delete(monster);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeSetupWorldArtFixture.Write(Path.GetDirectoryName(monster)!, 4);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        File.WriteAllText(statePath, JsonSerializer.Serialize(state with { UiPack = "" }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        var ui = NativeSetupBuilder.ResourceToFile(repository, state.UiPack);
        var uiDirectory = Path.GetDirectoryName(ui)!;
        var catalog = File.ReadAllBytes(ui);
        File.Delete(ui);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(ui, "{}");
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllBytes(ui, catalog);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeSetupUiFixture.Write(repository, complete: false, directory: uiDirectory);
        Devilution.Client.PresentationAssets.NativeUiPack.OpenDirectory(uiDirectory).Preflight();
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        NativeSetupUiFixture.Write(repository, directory: uiDirectory);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        foreach (var missing in new[] { "AMP", "HUD", "infravision" }) {
            NativeSetupUiFixture.Write(repository, directory: uiDirectory, missing: missing);
            Devilution.Client.PresentationAssets.NativeUiPack.OpenDirectory(uiDirectory).Preflight();
            Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        }
        NativeSetupUiFixture.Write(repository, directory: uiDirectory);

        // A catalog and its RGBA PNG can survive from schema 14 while the A3 plane is absent.
        foreach (var resource in packs) {
            var packDirectory = Path.GetDirectoryName(NativeSetupBuilder.ResourceToFile(repository, resource))!;
            var path = Path.Combine(packDirectory, resource == packs[2] ? "sprites/0.png" : NativeSetupWorldArtFixture.AtlasPath);
            var indexed = File.ReadAllBytes(path);
            File.WriteAllBytes(path, NativeSetupWorldArtFixture.WithoutIndexPlane(indexed));
            Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
            var type = indexed.AsSpan().IndexOf(Devilution.Client.PresentationAssets.NativeWorldAtlasIndices.ChunkName);
            var corrupt = (byte[])indexed.Clone();
            corrupt[type + 4] = 0; // Invalidate the zlib header, keeping the chunk present.
            File.WriteAllBytes(path, corrupt);
            Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
            File.WriteAllBytes(path, indexed);
        }
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        var uiAtlas = Path.Combine(uiDirectory, "atlases", "000.idx");
        var indices = File.ReadAllBytes(uiAtlas);
        File.Delete(uiAtlas);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllBytes(uiAtlas, new byte[indices.Length]);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllBytes(uiAtlas, indices);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        File.WriteAllText(statePath, JsonSerializer.Serialize(state with { AudioPack = "" }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        var audio = NativeSetupBuilder.ResourceToFile(repository, state.AudioPack);
        var audioDirectory = Path.GetDirectoryName(audio)!;
        var originalAudioCatalog = File.ReadAllBytes(audio);
        var completeAudio = NativeAudioPack.Open(audio).Catalog.Data;
        var townOnly = completeAudio with { Clips = completeAudio.Clips.Where(clip => clip.Id == "music/town").ToArray(), Dialogue = [] };
        townOnly = townOnly with { PackId = NativeAudioCatalogFormat.PackId(townOnly) };
        File.WriteAllBytes(audio, JsonSerializer.SerializeToUtf8Bytes(townOnly, NativeAudioCatalogFormat.Json));
        NativeAudioPack.Open(audio).Preflight();
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        File.WriteAllText(statePath, JsonSerializer.Serialize(state with { AudioPackId = townOnly.PackId }, json));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        // L16 bypasses the Never flag, so even a fully hashed pack needs Diablo's two Special samples.
        var noFinalBossSound = completeAudio with {
            Clips = completeAudio.Clips.Where(clip => clip.Id != NativeSoundId.Monster(2, NativeMonsterSound.Special, 2)).ToArray(),
        };
        noFinalBossSound = noFinalBossSound with { PackId = NativeAudioCatalogFormat.PackId(noFinalBossSound) };
        File.WriteAllBytes(audio, JsonSerializer.SerializeToUtf8Bytes(noFinalBossSound, NativeAudioCatalogFormat.Json));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state with { AudioPackId = noFinalBossSound.PackId }, json));
        NativeAudioPack.Open(audio).Preflight();
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, JsonSerializer.Serialize(state, json));

        // A different but complete pack still cannot stand in for the published generation.
        var substitute = completeAudio with { Clips = [..completeAudio.Clips,
            new("sfx/Substitute", NativeSoundFlags.Misc, completeAudio.Waves.Single().Sha256)] };
        substitute = substitute with { PackId = NativeAudioCatalogFormat.PackId(substitute) };
        File.WriteAllBytes(audio, JsonSerializer.SerializeToUtf8Bytes(substitute, NativeAudioCatalogFormat.Json));
        NativeAudioPack.Open(audio).Preflight();
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllBytes(audio, originalAudioCatalog);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var wave = Directory.GetFiles(Path.Combine(audioDirectory, "waves")).Single();
        var waveBytes = File.ReadAllBytes(wave);
        File.Delete(wave);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllBytes(wave, waveBytes);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        var damaged = (byte[])waveBytes.Clone();
        damaged[^2] ^= 1;
        File.WriteAllBytes(wave, damaged);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllBytes(wave, waveBytes);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        var hellRoot = Path.Combine(profile, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory);
        var hellPath = Path.Combine(hellRoot, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory, AuthoritativeHellPopulationMetadata.SetPiecesTableName);
        var hellText = File.ReadAllText(hellPath); File.Delete(hellPath);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(hellPath, hellText);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        HellMetadataTestFixture.WriteSidecar(profile, HellMetadataTestFixture.Load(HellMetadataTestFixture.CreateTables(paletteChange: 1)));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        HellMetadataTestFixture.WriteSidecar(profile);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        var cavesRoot = Path.Combine(profile, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory);
        var cavesPath = Path.Combine(cavesRoot, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory, AuthoritativeCavesPopulationMetadata.AutomapTableName);
        var cavesText = File.ReadAllText(cavesPath); File.Delete(cavesPath);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(cavesPath, cavesText);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        CavesMetadataTestFixture.WriteSidecar(profile, CavesMetadataTestFixture.Load(CavesMetadataTestFixture.CreateTables(paletteChange: 1)));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        CavesMetadataTestFixture.WriteSidecar(profile);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(Path.Combine(cavesRoot, "content-pack.json"), "not JSON");
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));

        File.Delete(NativeSetupBuilder.ResourceToFile(repository, packs[2]));
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
        File.WriteAllText(statePath, "not json");
        Assert.Null(NativeSetupBuilder.TryReuse(setup, repository, fingerprint));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InterruptedRepairAndLaterPublicationsKeepReferencedArt(bool differentSetupRoot)
    {
        var repository = FakeRepository();
        var setup = Directory.CreateDirectory(Path.Combine(root, "setup")).FullName;
        var profile = Directory.CreateDirectory(Path.Combine(setup, "profile-0123456789abcdef")).FullName;
        var fingerprint = new string('a', 64);
        var folders = new[] { "native-players", "native-scenes", "native-towners", "native-objects", "native-monsters",
            "native-items", "native-missiles", "native-ui", NativeAudioCatalogFormat.Folder, NativeMovieCatalogFormat.Folder };
        var catalogs = new[] { "native-player-catalog.json", "native-scene-catalog.json", "native-towner-catalog.json",
            "native-object-catalog.json", "native-monster-catalog.json", "native-item-catalog.json", "native-missile-catalog.json",
            NativeUiCatalogFormat.FileName, NativeAudioCatalogFormat.FileName, NativeMovieCatalogFormat.FileName };

        void Import(string[] packs)
        {
            for (var i = 0; i < NativeSetupWorldArtFixture.Folders.Length; i++)
                NativeSetupWorldArtFixture.Write(packs[i], i, catalogs[i]);
            NativeSetupUiFixture.Write(repository, directory: packs[7]);
            NativeSetupAudioFixture.Write(repository, packs[8]);
            NativeSetupMovieFixture.Write(repository, packs[9]);
        }
        NativeSetupState State(string[] packs)
        {
            var paths = packs.Select((pack, i) => NativeSetupBuilder.FileToResource(repository, pack, catalogs[i])).ToArray();
            return new(NativeSetupFingerprint.SchemaVersion, fingerprint, Path.Combine(root, "native", "DIABDAT.MPQ"), profile, new string('b', 64),
                paths[0], paths[1], paths[2], paths[3], paths[4], paths[5], paths[6], UiPack: paths[7], AudioPack: paths[8], MoviePack: paths[9]);
        }

        var otherBuild = "setup-" + new string('c', 16) + "-" + new string('d', 32);
        var art = NativeSetupBuilder.ClientAssetsDirectory(repository);
        var building = Path.Combine(art, "native-scenes", "." + otherBuild);
        var importing = Path.Combine(art, "native-audio", ".." + otherBuild + ".staging-" + new string('e', 32));
        using (NativeSetupBuilder.LeaseArtBuild(repository, otherBuild)) {
            Directory.CreateDirectory(building);
            Directory.CreateDirectory(importing);
            _ = NativeSetupBuilder.PublishArtPacks(setup, repository, fingerprint, Import, State);
            Assert.True(Directory.Exists(building));
            Assert.True(Directory.Exists(importing));
        }

        // A killed importer can leave both the outer staging path and its nested publication sibling.
        var live = NativeSetupBuilder.PublishArtPacks(setup, repository, fingerprint, Import, State);
        Assert.False(Directory.Exists(building));
        Assert.False(Directory.Exists(importing));
        var audioId = NativeAudioPack.Open(NativeSetupBuilder.ResourceToFile(repository, live.AudioPack)).Catalog.Data.PackId;
        Assert.Equal(audioId, live.AudioPackId);
        using (var currentState = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(setup, NativeSetupBuilder.StateFileName))))
            Assert.Equal(audioId, currentState.RootElement.GetProperty("audioPackId").GetString());
        var livePaths = new[] { live.PlayerPack, live.ScenePack, live.TownerPack, live.ObjectPack,
            live.MonsterPack, live.ItemPack, live.MissilePack, live.UiPack, live.AudioPack, live.MoviePack }
            .Select(path => NativeSetupBuilder.ResourceToFile(repository, path)).ToArray();
        // Repair a missing UI atlas under the same fingerprint.
        File.Delete(Path.Combine(Path.GetDirectoryName(livePaths[7])!, "atlases", "000.idx"));
        var current = Path.Combine(setup, NativeSetupBuilder.StateFileName);
        var original = File.ReadAllBytes(current);
        Assert.Throws<InvalidDataException>(() => NativeSetupBuilder.PublishArtPacks(setup, repository, fingerprint, packs => {
            Import(packs);
            var broken = Path.Combine(packs[0], NativeSetupWorldArtFixture.AtlasPath);
            File.WriteAllBytes(broken, NativeSetupWorldArtFixture.WithoutIndexPlane());
        }, State));
        Assert.Equal(original, File.ReadAllBytes(current));
        Assert.All(livePaths, path => Assert.True(File.Exists(path)));
        Assert.Throws<InvalidDataException>(() => NativeSetupBuilder.PublishArtPacks(setup, repository, fingerprint, packs => {
            Import(packs);
            var wave = Directory.GetFiles(Path.Combine(packs[8], "waves")).Single();
            File.WriteAllBytes(wave, [0]);
        }, State));
        Assert.Equal(original, File.ReadAllBytes(current));
        Assert.All(livePaths, path => Assert.True(File.Exists(path)));
        Assert.Throws<IOException>(() => NativeSetupBuilder.PublishArtPacks(setup, repository, fingerprint, Import, State, () => {
            Assert.All(livePaths, path => Assert.True(File.Exists(path)));
            Assert.Equal(original, File.ReadAllBytes(current));
            throw new IOException("interrupted before current.json switch");
        }));
        Assert.Equal(original, File.ReadAllBytes(current));
        Assert.All(livePaths, path => Assert.True(File.Exists(path)));
        foreach (var folder in folders)
            Assert.Single(Directory.EnumerateDirectories(Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), folder), "setup-*"));
        using var lease = NativeArtLease.Open(Path.GetDirectoryName(livePaths[1])!);
        using var otherClientLease = NativeArtLease.Open(Path.GetDirectoryName(livePaths[1])!);
        var destination = differentSetupRoot
            ? Directory.CreateDirectory(Path.Combine(root, "other-setup")).FullName : setup;
        var repaired = NativeSetupBuilder.PublishArtPacks(destination, repository, fingerprint, Import, State, () => {
            var path = NativeSetupBuilder.ArtPublicationLockPath(repository);
            Assert.True(File.Exists(path));
            Assert.Throws<IOException>(() => { using var competing = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); });
        });
        Assert.NotEqual(live.UiPack, repaired.UiPack);
        Assert.NotEqual(live.AudioPack, repaired.AudioPack);
        Assert.NotEqual(live.MoviePack, repaired.MoviePack);
        NativeMoviePack.Open(NativeSetupBuilder.ResourceToFile(repository, repaired.MoviePack)).Preflight();
        NativeAudioPack.Open(NativeSetupBuilder.ResourceToFile(repository, repaired.AudioPack)).Preflight();
        var replacement = Path.Combine(destination, NativeSetupBuilder.StateFileName);
        Assert.Equal(repaired, JsonSerializer.Deserialize<NativeSetupState>(File.ReadAllBytes(replacement),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(NativeSetupBuilder.ResourceToFile(repository, repaired.UiPack))!, "atlases", "000.idx")));
        Assert.All(livePaths, path => Assert.True(File.Exists(path)));
        // A client using the original catalog must still load an atlas it never opened before.
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(livePaths[3])!, NativeSetupWorldArtFixture.AtlasPath)));
        lease.Dispose();
        otherClientLease.Dispose();
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(livePaths[1])!, NativeArtLease.LeaseName)));
        _ = NativeSetupBuilder.PublishArtPacks(destination, repository, fingerprint, Import, State);
        if (differentSetupRoot) {
            Assert.Equal(original, File.ReadAllBytes(current));
            Assert.All(livePaths, path => Assert.True(File.Exists(path)));
            File.Delete(current);
            _ = NativeSetupBuilder.PublishArtPacks(destination, repository, fingerprint, Import, State);
        }
        Assert.All(livePaths, path => Assert.False(File.Exists(path)));
        Assert.False(File.Exists(NativeSetupBuilder.ResourceToFile(repository, repaired.ScenePack)));
        foreach (var folder in folders)
            Assert.Single(Directory.EnumerateDirectories(Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), folder), "setup-*"));
    }

    [Theory]
    [InlineData("sfx/misc/walk1.wav")]
    [InlineData("monsters/zombie/zombiea1.wav")]
    [InlineData("music/dintro.wav")]
    [InlineData("music/dintro.mp3")]
    public void LooseAudioAdditionsEditsAndRemovalsInvalidateSetup(string relative)
    {
        var repository = FakeRepository();
        var archive = Path.Combine(root, "DIABDAT.MPQ");
        File.WriteAllBytes(archive, [1]);
        var original = NativeSetupFingerprint.Compute(repository, archive);
        var wave = Path.Combine(repository, "assets", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(wave)!);
        File.WriteAllBytes(wave, [8, 9]);
        var added = NativeSetupFingerprint.Compute(repository, archive);
        Assert.NotEqual(original, added);
        var timestamp = File.GetLastWriteTimeUtc(wave);
        File.WriteAllBytes(wave, [8, 10]);
        File.SetLastWriteTimeUtc(wave, timestamp);
        Assert.NotEqual(added, NativeSetupFingerprint.Compute(repository, archive));
        File.Delete(wave);
        Assert.Equal(original, NativeSetupFingerprint.Compute(repository, archive));
    }

    [Fact]
    public void EditingTheLocalInfravisionOverrideInvalidatesSetup()
    {
        var repository = FakeRepository();
        var archive = Path.Combine(root, "DIABDAT.MPQ");
        File.WriteAllBytes(archive, [1]);
        var before = NativeSetupFingerprint.Compute(repository, archive);
        var path = Path.Combine(repository, "assets", "plrgfx", "infra.trn");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var translation = new byte[256];
        File.WriteAllBytes(path, translation);
        var added = NativeSetupFingerprint.Compute(repository, archive);
        Assert.NotEqual(before, added);
        translation[42] = 7;
        File.WriteAllBytes(path, translation);
        Assert.NotEqual(added, NativeSetupFingerprint.Compute(repository, archive));
        File.Delete(path);
        Assert.Equal(before, NativeSetupFingerprint.Compute(repository, archive));
    }

    private string FakeRepository()
    {
        var repository = Path.Combine(root, "repository");
        foreach (var input in NativeSetupFingerprint.InputPaths) {
            var path = Path.Combine(repository, input);
            if (Path.GetExtension(input) is ".txt" or ".tsv" or ".dun" or ".cs" or ".cpp") {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, input);
            } else {
                Directory.CreateDirectory(path);
                File.WriteAllText(Path.Combine(path, "input.txt"), input);
            }
        }
        return repository;
    }
}
