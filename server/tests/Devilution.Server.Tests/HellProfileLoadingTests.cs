using Devilution.Data;
using Devilution.Diablo;
using Devilution.Domain;
using Devilution.Tests;
using Devilution.Server.Stores;
using Godevilution.Tools;
using Xunit;

namespace Devilution.Server.Tests;

/** The host receives detached content packs, never archive paths. Older profiles have no Hell sidecar. */
public sealed class HellProfileLoadingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("hell-profile-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void ProfileSidecarLoadsThroughTheProductionPackLoaderWithoutEnablingHellRouting()
    {
        HellMetadataTestFixture.WriteSidecar(root);
        var expected = HellMetadataTestFixture.Metadata;
        var loaded = HellPopulationMetadataCompiler.LoadProfileDirectory(root);
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory));
        var manifest = new ContentManifest("profile", "1", [pack]);
        var composed = ComposedContent.Compose(manifest);
        Assert.Equal(expected.Fingerprint, AuthoritativeHellPopulationMetadata.LoadProfileSidecar(composed.Manifest)!.Fingerprint);
        Assert.Equal(expected.ManifestHash, loaded.ManifestHash);
        Assert.Equal(NativeDungeonFamilies.Hell.MetadataSource + AuthoritativeHellPopulationMetadata.AutomapTableName,
            pack.Tables.Single(t => t.SourcePath.EndsWith(AuthoritativeHellPopulationMetadata.AutomapTableName, StringComparison.Ordinal)).SourcePath);
        Assert.False(NativeDungeonFamilies.Hell.Available);
        Assert.False(NativeDungeonFamilies.IsAvailable(13));
        Assert.True(NativeDungeonFamilies.MaximumAvailableDepth < 13);
        Assert.Equal(NativeDungeonFamilies.Hell, AuthoritativeHellGenerator.Descriptor);
    }

    [Theory(Explicit = true)]
    [InlineData(0U)]
    [InlineData(1U)]
    [InlineData(2U)]
    public void RealSetupLoadsAllClassProfilesWithAndWithoutTheOptionalSidecar(uint classId)
    {
        var profile = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_HELL_PROFILE");
        Assert.False(string.IsNullOrWhiteSpace(profile), "Set GODEVILUTION_NATIVE_HELL_PROFILE to the setup-built profile.");
        var packs = new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry", "native_catacombs_population" }
            .Select(n => ContentPackLoader.LoadManifestDirectory(Path.Combine(profile!, n))).ToArray();
        var hell = ContentPackLoader.LoadManifestDirectory(Path.Combine(profile!, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory));
        var expected = HellPopulationMetadataCompiler.LoadProfileDirectory(profile!);
        var content = ComposedContent.Compose(new ContentManifest(packs[0].Id, packs[0].Version, packs.Append(hell)));
        var withHell = DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap.ActivateNativeTownClass(content, classId, 2588);
        Assert.Equal(expected.Fingerprint, withHell.NativeHellMetadata!.Fingerprint);
        Assert.NotNull(withHell.NativeCatacombsMetadata);
        Assert.DoesNotContain(withHell.Simulation.WorldState.World!.WarpTargets, w => w.TargetLevelId >= 13);
        var oldContent = ComposedContent.Compose(new ContentManifest(packs[0].Id, packs[0].Version, packs));
        var old = DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap.ActivateNativeTownClass(oldContent, classId, 2588);
        Assert.Null(old.NativeHellMetadata);
        Assert.Equal(old.NativeCatacombsMetadata!.Fingerprint, withHell.NativeCatacombsMetadata!.Fingerprint);
        // No gameplay or cohort-format change: the old profile still captures/restores into a fresh simulation.
        var runtime = old.Simulation.CreateRuntime(old.PlayerLoadouts.CreateTemplate("legacy", classId, null, null, null, 0));
        runtime.Write("legacy", player => player.EntityId = 900_001);
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(old.Simulation.CaptureCohortState(runtime));
        var fresh = old.CohortCandidateFactory!(codec.Deserialize(bytes));
        Assert.Equal(bytes, codec.Serialize(fresh.Simulation.CaptureCohortState(fresh.CreateRuntime())));
    }

    [Fact]
    public void OlderProfilesStayOptionalWhilePresentIncompleteOrMisidentifiedSidecarsFailClosed()
    {
        var old = new ContentPack("old", "1", [TsvTable.Parse("old.tsv", "id\n1\n")]);
        Assert.Null(AuthoritativeHellPopulationMetadata.LoadProfileSidecar(new("old", "1", [old])));
        HellMetadataTestFixture.WriteSidecar(root);
        var sidecar = Path.Combine(root, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory);
        File.Delete(Path.Combine(sidecar, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory, AuthoritativeHellPopulationMetadata.PalettesTableName));
        Assert.Throws<InvalidDataException>(() => HellPopulationMetadataCompiler.LoadProfileDirectory(root));
        HellMetadataTestFixture.WriteSidecar(root);
        File.WriteAllText(Path.Combine(sidecar, ContentPackLoader.ManifestFileName), "{\"formatVersion\":1,\"id\":\"wrong\",\"version\":\"1.0.0\"}");
        Assert.Throws<InvalidDataException>(() => HellPopulationMetadataCompiler.LoadProfileDirectory(root));
    }
}
