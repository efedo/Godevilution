using Devilution.Data;
using Devilution.Diablo;
using Devilution.Domain;
using Devilution.Tests;
using Devilution.Server.Stores;
using Godevilution.Tools;
using Xunit;

namespace Devilution.Server.Tests;

/** The host receives detached content packs, never archive paths. Older profiles have no Caves sidecar. */
public sealed class CavesProfileLoadingTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("caves-profile-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void ProfileSidecarLoadsThroughTheProductionPackLoaderWithCavesFamilyAvailable()
    {
        CavesMetadataTestFixture.WriteSidecar(root);
        var expected = CavesMetadataTestFixture.Metadata;
        var loaded = CavesPopulationMetadataCompiler.LoadProfileDirectory(root);
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory));
        var manifest = new ContentManifest("profile", "1", [pack]);
        var composed = ComposedContent.Compose(manifest);
        Assert.Equal(expected.Fingerprint, AuthoritativeCavesPopulationMetadata.LoadProfileSidecar(composed.Manifest)!.Fingerprint);
        Assert.Equal(expected.ManifestHash, loaded.ManifestHash);
        Assert.Equal(NativeDungeonFamilies.Caves.MetadataSource + AuthoritativeCavesPopulationMetadata.AutomapTableName,
            pack.Tables.Single(t => t.SourcePath.EndsWith(AuthoritativeCavesPopulationMetadata.AutomapTableName, StringComparison.Ordinal)).SourcePath);
        Assert.True(NativeDungeonFamilies.Caves.Available);
        Assert.True(NativeDungeonFamilies.IsAvailable(9));
        Assert.Equal(12, NativeDungeonFamilies.MaximumAvailableDepth);
        Assert.Equal(NativeDungeonFamilies.Caves, AuthoritativeNativeDungeonFamilyContext.For(AuthoritativeNativeDungeonFamily.Caves, 9).Descriptor);
    }

    [Theory(Explicit = true)]
    [InlineData(0U)]
    [InlineData(1U)]
    [InlineData(2U)]
    public void RealSetupLoadsAllClassProfilesWithAndWithoutTheOptionalSidecar(uint classId)
    {
        var profile = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_CAVES_PROFILE");
        Assert.False(string.IsNullOrWhiteSpace(profile), "Set GODEVILUTION_NATIVE_CAVES_PROFILE to the setup-built profile.");
        var packs = new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry", "native_catacombs_population" }
            .Select(n => ContentPackLoader.LoadManifestDirectory(Path.Combine(profile!, n))).ToArray();
        var caves = ContentPackLoader.LoadManifestDirectory(Path.Combine(profile!, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory));
        var expected = CavesPopulationMetadataCompiler.LoadProfileDirectory(profile!);
        var content = ComposedContent.Compose(new ContentManifest(packs[0].Id, packs[0].Version, packs.Append(caves)));
        var withCaves = DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap.ActivateNativeTownClass(content, classId, 2588);
        Assert.Equal(expected.Fingerprint, withCaves.NativeCavesMetadata!.Fingerprint);
        Assert.NotNull(withCaves.NativeCatacombsMetadata);
        Assert.Contains(withCaves.Simulation.WorldState.World!.WarpTargets, w => w.SourceLevelId == 8 && w.TargetLevelId == 9);
        var oldContent = ComposedContent.Compose(new ContentManifest(packs[0].Id, packs[0].Version, packs));
        var old = DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap.ActivateNativeTownClass(oldContent, classId, 2588);
        Assert.Null(old.NativeCavesMetadata);
        Assert.Equal(old.NativeCatacombsMetadata!.Fingerprint, withCaves.NativeCatacombsMetadata!.Fingerprint);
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
        Assert.Null(AuthoritativeCavesPopulationMetadata.LoadProfileSidecar(new("old", "1", [old])));
        CavesMetadataTestFixture.WriteSidecar(root);
        var sidecar = Path.Combine(root, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory);
        File.Delete(Path.Combine(sidecar, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory, AuthoritativeCavesPopulationMetadata.PalettesTableName));
        Assert.Throws<InvalidDataException>(() => CavesPopulationMetadataCompiler.LoadProfileDirectory(root));
        CavesMetadataTestFixture.WriteSidecar(root);
        File.WriteAllText(Path.Combine(sidecar, ContentPackLoader.ManifestFileName), "{\"formatVersion\":1,\"id\":\"wrong\",\"version\":\"1.0.0\"}");
        Assert.Throws<InvalidDataException>(() => CavesPopulationMetadataCompiler.LoadProfileDirectory(root));
    }
}
