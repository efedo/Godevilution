using System.Text.Json;
using Devilution.Tools.NativePlayerArt;
using Devilution.Tools.NativeSceneArt;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class NativeSceneArtImporterTests
{
    [Fact]
    public void CavesImportUsesL3MicrosSharedL1SpecialsAndBindsEveryCavesDepth()
    {
        using var f = new SceneImportFixture();
        var synthetic = BuildSyntheticFamily();
        var cavesMin = new byte[20 * sizeof(ushort)];
        synthetic.Min.AsSpan(0, 10 * sizeof(ushort)).CopyTo(cavesMin.AsSpan(10 * sizeof(ushort)));
        f.WriteSource("levels/l3data/l3.cel", synthetic.Cel);
        f.WriteSource("levels/l3data/l3.min", cavesMin);
        f.WriteSource("levels/l3data/l3.til", new byte[8]);
        f.WriteSource("levels/l3data/l3.sol", [0, synthetic.Sol[0]]);
        f.WriteSource("levels/l2data/l2.cel", BuildCelFile([[0x80]]));
        f.WriteSource("levels/l2data/l2.min", new byte[10 * sizeof(ushort)]);
        f.WriteSource("levels/l2data/l2.til", new byte[8]);
        f.WriteSource("levels/l2data/l2.sol", [0]);
        f.WriteSource("levels/l2data/l2_1.pal", BuildPalette());
        f.WriteSource("levels/l2data/l2s.cel", BuildSpecialCel());
        for (var palette = 1; palette <= 4; palette++) f.WriteSource($"levels/l3data/l3_{palette}.pal", BuildPalette());
        var loaded = NativePlayerArtProfiles.LoadDirectories([f.ProfileRoot]);
        var profiles = new NativePlayerArtProfileSet(loaded.ContentManifestHashes, [.. loaded.LevelBindings,
            .. Enumerable.Range(5, 4).Select(level => new NativePlayerArtLevelBinding(f.ManifestHash, (uint)level, "catacombs")),
            .. Enumerable.Range(9, 4).Select(level => new NativePlayerArtLevelBinding(f.ManifestHash, (uint)level, "caves"))]);
        var output = Path.Combine(f.Root, "caves");
        NativeSceneArtCompiler.Import(f.Options(output), profiles);
        var json = File.ReadAllText(Path.Combine(output, "native-scene-catalog.json"));
        Assert.True(NativeSceneCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        for (uint level = 9; level <= 12; level++) {
            Assert.True(catalog!.TryResolveFamily(f.ManifestHash, level, out var family));
            Assert.Equal(NativeSceneLocation.Caves, family.Location);
            Assert.Equal(10, family.MicroTileLength);
            Assert.True(family.HasValidFinePieceLayer(1, 1, [1]));
        }
        using var document = JsonDocument.Parse(json);
        Assert.Equal(4, document.RootElement.GetProperty("families").GetArrayLength());
        var caves = document.RootElement.GetProperty("families").EnumerateArray().Single(v => v.GetProperty("location").GetString() == "caves");
        var paths = caves.GetProperty("sourceHashes").EnumerateArray().Select(v => v.GetProperty("path").GetString()).ToArray();
        Assert.Contains("levels/l1data/l1s.cel", paths);
        Assert.DoesNotContain("levels/l3data/l3s.cel", paths);
        for (var palette = 1; palette <= 4; palette++) Assert.Contains($"levels/l3data/l3_{palette}.pal", paths);
        File.Delete(Path.Combine(f.SourceRoot, "levels/l3data/l3.min"));
        var failed = Path.Combine(f.Root, "missing");
        Assert.ThrowsAny<Exception>(() => NativeSceneArtCompiler.Import(f.Options(failed), profiles));
        Assert.False(Directory.Exists(failed));
    }
}
