using System.Reflection;
using System.Text.Json;
using Devilution.Tests;
using Godevilution.Tools;
using Godevilution.Tools.Setup;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Exercises the same publication and reuse path as Build with genuine, archive-free Caves metadata. */
public sealed class NativeSetupProfilePublicationTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("native-profile-repair-").FullName;
    private const string ContentHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData("missing-table")]
    [InlineData("corrupt-table")]
    [InlineData("missing-sidecar")]
    [InlineData("corrupt-manifest")]
    public void RebuildPublishesRepairedSidecarDespiteIdenticalProfileJsonAndPreservesSessions(string damage)
    {
        var setup = Directory.CreateDirectory(Path.Combine(root, "setup")).FullName;
        var published = Publish(setup, BuiltProfile(setup, "first"));
        var json = File.ReadAllBytes(Path.Combine(published, NativeSetupBuilder.TownProfileFileName));
        var state = WriteReusableState(setup, published);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, root, state.Fingerprint));
        var saveRoot = Directory.CreateDirectory(Path.Combine(published, "sessions", "resume")).FullName;
        byte[] save = [0x40, 1, 255, 0, 3];
        var savePath = Path.Combine(saveRoot, "cohort.json"); File.WriteAllBytes(savePath, save);
        var lockPath = Path.Combine(saveRoot, "launcher.lock");
        using (var sessionLock = new FileStream(lockPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None)) {
            var caves = Path.Combine(published, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory);
            var table = Path.Combine(caves, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory, AuthoritativeCavesPopulationMetadata.AutomapTableName);
            switch (damage) {
            case "missing-table": File.Delete(table); break;
            case "corrupt-table": File.WriteAllText(table, "corrupt"); break;
            case "missing-sidecar": Directory.Delete(caves, true); break;
            case "corrupt-manifest": File.WriteAllText(Path.Combine(caves, "content-pack.json"), "{broken"); break;
            default: throw new ArgumentOutOfRangeException(nameof(damage));
            }
            Assert.Null(NativeSetupBuilder.TryReuse(setup, root, state.Fingerprint));
            var rebuilt = BuiltProfile(setup, "rebuilt");
            Assert.Equal(json, File.ReadAllBytes(Path.Combine(rebuilt, NativeSetupBuilder.TownProfileFileName)));
            Assert.Equal(published, Publish(setup, rebuilt));
            // Success must publish the real repaired files, not merely retain the matching outer JSON.
            Assert.Equal(CavesMetadataTestFixture.Metadata.Fingerprint,
                CavesPopulationMetadataCompiler.LoadProfileDirectory(published).Fingerprint);
            Assert.NotNull(NativeSetupBuilder.TryReuse(setup, root, state.Fingerprint));
            Assert.Equal(save, File.ReadAllBytes(savePath));
            sessionLock.WriteByte(0x7F); sessionLock.Flush();
        }
        Assert.Equal(new byte[] { 0x7F }, File.ReadAllBytes(lockPath));
        Assert.Equal(json, File.ReadAllBytes(Path.Combine(published, NativeSetupBuilder.TownProfileFileName)));
        Assert.Empty(Directory.EnumerateDirectories(setup, ".profile-data-*"));
    }

    [Fact]
    public void PreBannerArtSetupRequiresRebuildAndKeepsItsProfilePath()
    {
        var setup = Directory.CreateDirectory(Path.Combine(root, "setup")).FullName;
        var profile = Publish(setup, BuiltProfile(setup, "schema-25"));
        var old = WriteReusableState(setup, profile, schema: 25);
        Assert.Null(NativeSetupBuilder.TryReuse(setup, root, old.Fingerprint));

        Assert.Equal(profile, Publish(setup, BuiltProfile(setup, "repaired")));
        var rebuilt = WriteReusableState(setup, profile);
        Assert.NotNull(NativeSetupBuilder.TryReuse(setup, root, rebuilt.Fingerprint));
    }

    [Fact]
    public void UpdatedProfileMetadataAlsoKeepsExistingSessionStorageAtItsOriginalPath()
    {
        var setup = Directory.CreateDirectory(Path.Combine(root, "setup")).FullName;
        var published = Publish(setup, BuiltProfile(setup, "first"));
        var saves = Directory.CreateDirectory(Path.Combine(published, "sessions", "save")).FullName;
        var save = Path.Combine(saves, "checkpoint"); File.WriteAllText(save, "retained checkpoint");
        var rebuilt = BuiltProfile(setup, "updated", revision: 2);
        var expectedJson = File.ReadAllBytes(Path.Combine(rebuilt, NativeSetupBuilder.TownProfileFileName));
        Assert.Equal(published, Publish(setup, rebuilt));
        Assert.Equal(expectedJson, File.ReadAllBytes(Path.Combine(published, NativeSetupBuilder.TownProfileFileName)));
        Assert.Equal("retained checkpoint", File.ReadAllText(save));
    }

    private static string BuiltProfile(string setup, string name, int revision = 1)
    {
        var profile = Directory.CreateDirectory(Path.Combine(setup, ".build-" + name, "all-classes")).FullName;
        File.WriteAllText(Path.Combine(profile, NativeSetupBuilder.TownProfileFileName), JsonSerializer.Serialize(new { contentManifestHash = ContentHash, revision }));
        foreach (var pack in new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry", "native_catacombs_population" }) {
            var directory = Directory.CreateDirectory(Path.Combine(profile, pack)).FullName;
            File.WriteAllText(Path.Combine(directory, "content-pack.json"), "{}");
        }
        CavesMetadataTestFixture.WriteSidecar(profile);
        HellMetadataTestFixture.WriteSidecar(profile);
        NativeCampaignCathedralTests.WriteQuestPack(profile);
        NativeCampaignCatacombsTests.WriteSyntheticMaps(profile);
        NativeCampaignSetLevelsTests.WriteSetLevelAssets(profile, includeBetrayer: true);
        return profile;
    }

    private NativeSetupState WriteReusableState(string setup, string published, int schema = NativeSetupFingerprint.SchemaVersion)
    {
        var catalogs = Enumerable.Range(0, 7).Select(i => {
            var path = Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(root), "pack-" + i, "catalog.json");
            NativeSetupWorldArtFixture.Write(Path.GetDirectoryName(path)!, i);
            return NativeSetupBuilder.FileToResource(root, Path.GetDirectoryName(path)!, "catalog.json");
        }).ToArray();
        var audioFixture = NativeSetupAudioFixture.Write(root);
        var movieFixture = NativeSetupMovieFixture.Write(root);
        var catacombsQuestFingerprint = AuthoritativeCatacombsQuestAssets.LoadDirectory(
            Path.Combine(published, AuthoritativeCatacombsQuestAssets.DirectoryName)).Fingerprint;
        var state = new NativeSetupState(schema, new string('a', 64), "DIABDAT.MPQ",
            published, ContentHash, catalogs[0], catalogs[1], catalogs[2], catalogs[3], catalogs[4], catalogs[5], catalogs[6], CavesMetadataTestFixture.Metadata.Fingerprint, HellMetadataTestFixture.Metadata.Fingerprint, NativeSetupUiFixture.Write(root), audioFixture.Resource, audioFixture.PackId, movieFixture.Resource, movieFixture.PackId, catacombsQuestFingerprint,
            AuthoritativeSetLevelAssets.LoadDirectory(Path.Combine(published, AuthoritativeSetLevelAssets.DirectoryName)).Fingerprint);
        File.WriteAllText(Path.Combine(setup, NativeSetupBuilder.StateFileName), JsonSerializer.Serialize(state,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return state;
    }

    private static string Publish(string setup, string built)
        => (string)typeof(NativeSetupBuilder).GetMethod("PublishProfile", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [setup, built])!;
}
