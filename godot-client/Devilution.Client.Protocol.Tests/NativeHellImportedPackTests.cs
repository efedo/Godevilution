using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Tools.NativeMonsterArt;
using Devilution.Tools.NativeObjectArt;
using Devilution.Tools.NativePlayerArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Local-only verification of a real archive import; generated pixels are never retained in the repository. */
public sealed class NativeHellImportedPackTests(ITestOutputHelper output)
{
    [Fact(Explicit = true)]
    public void RealImportedPacksCoverEveryHellDepthPoolUniqueObjectItemAndMissileWithoutFallback()
    {
        var setup = Environment.GetEnvironmentVariable("GODEVILUTION_HELL_ART_SETUP_DIRECTORY");
        Assert.False(string.IsNullOrWhiteSpace(setup));
        using var state = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(setup!, "current.json")));
        var root = RepositoryRoot();
        string State(string name) => state.RootElement.GetProperty(name).GetString()!;
        string Resource(string name) => Path.Combine(root, "godot-client/Devilution.Client", State(name)["res://".Length..]);
        var profile = State("profileDirectory"); var hash = State("contentManifestHash");
        Assert.Equal(12, state.RootElement.GetProperty("schemaVersion").GetInt32());
        var selected = NativeMonsterArtProfiles.Load([profile]);
        var playerBindings = NativePlayerArtProfiles.LoadDirectories([profile]).LevelBindings;
        Assert.Equal(new uint[] { 13, 14, 15, 16 }, playerBindings.Where(b => b.Location == "hell").Select(b => b.LevelId));
        var scenePath = Resource("scenePack");
        Assert.True(NativeSceneCatalog.TryParse(File.ReadAllText(scenePath), out var scenes, out var errors), string.Join(" ", errors));
        var objectsPath = Path.Combine(Path.GetDirectoryName(Resource("objectPack"))!, NativeObjectArtCompiler.HellCatalogFileName);
        Assert.True(NativeObjectCatalog.TryParse(File.ReadAllText(objectsPath), out var objects, out errors), string.Join(" ", errors));
        var monsterPath = Resource("monsterPack");
        Assert.True(NativeMonsterCatalog.TryParse(File.ReadAllText(monsterPath), out var monsters, out errors), string.Join(" ", errors));
        Assert.True(NativeSpriteCatalog.TryParse(File.ReadAllText(Resource("itemPack")), "items", out var items, out var diagnostic), diagnostic);
        Assert.True(NativeSpriteCatalog.TryParse(File.ReadAllText(Resource("missilePack")), "missiles", out var missiles, out diagnostic), diagnostic);
        var metadata = AuthoritativeHellPopulationMetadata.FromProfileSidecar(ContentPackLoader.LoadManifestDirectory(
            Path.Combine(profile, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory)));
        for (uint level = 13; level <= 16; level++) {
            Assert.True(scenes!.TryResolveFamily(hash, level, out var scene)); Assert.Equal(NativeSceneLocation.Hell, scene.Location);
            var generated = AuthoritativeHellGenerator.Generate((int)level, 2588, AuthoritativeHellEntry.Main, metadata.SetPieces);
            var pieces = AuthoritativeHellPieceMaterializer.Materialize(generated, metadata.Geometry.Pieces).Select(v => (uint)v).ToArray();
            Assert.True(scene.HasValidFinePieceLayer(112, 112, pieces));
            Assert.True(objects!.SupportsBinding(hash, level)); Assert.True(monsters!.SupportsBinding(hash, level));
            Assert.True(items!.SupportsBinding(hash, level)); Assert.True(missiles!.SupportsBinding(hash, level));
            foreach (var spec in NativeObjectArtDefinitions.Vanilla)
                Assert.True(objects.TryResolveFrame(spec.Id, (uint)spec.MinimumFrames, out _), $"L{level} object {spec.Id}");
            foreach (var type in selected.Types.Where(t => t.Location == "hell")) CheckMonster(type.Type, null);
            foreach (var unique in selected.UniqueTypes.Where(t => t.Location == "hell")) CheckMonster(unique.Type, unique.UniqueType);
            foreach (var graphic in NativeMissileGraphics.All.Where(g => g.Name.Length != 0))
                Assert.True(missiles.TryGetClip("missile", graphic.Id, hash, level, out _), $"L{level} missile {graphic.Symbol}");
            for (var drop = 0; drop < 35; drop++) Assert.True(items.TryGetClip("drop", drop, hash, level, out _));
            foreach (var atlas in scene.Atlases) CheckPng(scenePath, atlas.Path, atlas.Width, atlas.Height, atlas.Sha256);
            void CheckMonster(int type, int? unique) {
                var definition = selected.Definitions[type];
                for (var graphic = 0; graphic < (definition.HasSpecial ? 6 : 5); graphic++)
                    if (definition.Frames[graphic] > 0)
                        Assert.True(monsters.TryGetClip((uint)type, unique, "hell", graphic + 1, out _), $"L{level} monster {type}/{unique} graphic {graphic}");
            }
        }
        foreach (var atlas in objects!.Atlases) CheckPng(objectsPath, atlas.Path, atlas.Width, atlas.Height, atlas.Sha256);
        foreach (var atlas in monsters!.Atlases) CheckPng(monsterPath, atlas.Path, atlas.Width, atlas.Height, atlas.Sha256);
        foreach (var (catalog, path) in new[] { (items!, Resource("itemPack")), (missiles!, Resource("missilePack")) })
            foreach (var atlas in catalog.Data.Atlases) CheckPng(path, atlas.Path, atlas.Width, atlas.Height, atlas.Sha256);
        output.WriteLine($"Hell import: {selected.Types.Count(t => t.Location == "hell")} base types; "
            + $"{selected.UniqueTypes.Count(t => t.Location == "hell")} uniques; {objects.Objects.Count} objects; "
            + $"{NativeMissileGraphics.All.Count(g => g.Name.Length != 0)} named missile graphics; all L13-L16 bindings and PNG hashes valid.");
    }

    private static void CheckPng(string catalogPath, string relative, int width, int height, string hash)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(catalogPath)!, relative));
        Assert.Equal(width, (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(height, (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4)));
        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }
    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "assets/txtdata/monsters/monstdat.tsv"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
