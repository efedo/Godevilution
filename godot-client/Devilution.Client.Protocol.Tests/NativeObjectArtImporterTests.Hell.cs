using System.Text;
using Devilution.Tools.NativePlayerArt;
using Devilution.Tools.NativeObjectArt;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class NativeObjectArtImporterTests
{
    [Fact]
    public void EveryVanillaObjectIncludingDiabloGoodiesResolvesInTheHellSiblingCatalog()
    {
        using var f = new NativeObjectProfileFixture();
        var source = Path.Combine(f.Root, "hell-source");
        WriteSyntheticOriginalFiles(source);
        foreach (var group in NativeObjectArtDefinitions.Vanilla.GroupBy(v => v.Stem))
            File.WriteAllBytes(Path.Combine(source, "objects", group.Key + ".cel"), BuildCel(group.First().Width, group.Max(v => v.MinimumFrames)));
        Directory.CreateDirectory(Path.Combine(source, "levels/l4data"));
        File.WriteAllBytes(Path.Combine(source, "levels/l4data/l4_1.pal"), new byte[768]);
        var loaded = NativePlayerArtProfiles.LoadDirectories([f.ProfileDirectory]); var hash = loaded.ContentManifestHashes.Single();
        var profiles = new NativePlayerArtProfileSet(loaded.ContentManifestHashes, [.. loaded.LevelBindings,
            .. Enumerable.Range(13, 4).Select(level => new NativePlayerArtLevelBinding(hash, (uint)level, "hell"))]);
        var output = Path.Combine(f.Root, "hell-output");
        NativeObjectArtCompiler.Import(new(source, f.TextDataRoot, [], output), profiles);
        var json = File.ReadAllText(Path.Combine(output, NativeObjectArtCompiler.HellCatalogFileName), Encoding.UTF8);
        Assert.True(NativeObjectCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        Assert.Equal(NativeObjectArtDefinitions.Vanilla.Select(v => v.Id), catalog!.Objects.Select(v => v.NativeObjectId));
        foreach (var definition in NativeObjectArtDefinitions.Vanilla) {
            Assert.True(catalog.TryGetObject(definition.Id, out _));
            Assert.True(catalog.TryResolveFrame(definition.Id, 1, out _));
            Assert.True(catalog.TryResolveFrame(definition.Id, (uint)definition.MinimumFrames, out _));
        }
        // Hell has no doors; the shared catalog still validates their frames above without inventing L4 door owners.
        for (uint level = 13; level <= 16; level++) foreach (var definition in NativeObjectArtDefinitions.Vanilla.Where(v => v.Id is not (1 or 2 or 42 or 43 or 74 or 75))) {
            Assert.True(catalog.SupportsBinding(hash, level));
            var state = new ObjectSnapshot { EntityId = 100, LevelId = level, PositionX = 50, PositionY = 50,
                NativeObjectId = definition.Id, AnimationFrame = (uint)definition.MinimumFrames };
            Assert.True(NativeObjectPresentation.TryResolve(catalog, state, hash, level, out var resolved, out var diagnostic), diagnostic);
            Assert.Equal((uint)definition.MinimumFrames, resolved!.NativeFrame);
            Assert.Equal(definition.Width, resolved.NativeWidth);
        }
        File.Delete(Path.Combine(source, "objects", NativeObjectArtDefinitions.Vanilla.Single(v => v.Id == 80).Stem + ".cel"));
        var failed = Path.Combine(f.Root, "missing-hell-cauldron");
        Assert.ThrowsAny<Exception>(() => NativeObjectArtCompiler.Import(new(source, f.TextDataRoot, [], failed), profiles));
        Assert.False(Directory.Exists(failed));
    }
}
