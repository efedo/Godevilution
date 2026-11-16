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
    public void EveryVanillaObjectAndEveryL3DoorFrameResolvesInTheCavesSiblingCatalog()
    {
        using var f = new NativeObjectProfileFixture();
        var source = Path.Combine(f.Root, "caves-source");
        WriteSyntheticOriginalFiles(source);
        foreach (var group in NativeObjectArtDefinitions.Vanilla.GroupBy(v => v.Stem))
            File.WriteAllBytes(Path.Combine(source, "objects", group.Key + ".cel"), BuildCel(group.First().Width, group.Max(v => v.MinimumFrames)));
        Directory.CreateDirectory(Path.Combine(source, "levels/l3data"));
        File.WriteAllBytes(Path.Combine(source, "levels/l3data/l3_1.pal"), new byte[768]);
        var loaded = NativePlayerArtProfiles.LoadDirectories([f.ProfileDirectory]); var hash = loaded.ContentManifestHashes.Single();
        var profiles = new NativePlayerArtProfileSet(loaded.ContentManifestHashes, [.. loaded.LevelBindings,
            .. Enumerable.Range(9, 4).Select(level => new NativePlayerArtLevelBinding(hash, (uint)level, "caves"))]);
        var output = Path.Combine(f.Root, "caves-output");
        NativeObjectArtCompiler.Import(new(source, f.TextDataRoot, [], output), profiles);
        var json = File.ReadAllText(Path.Combine(output, NativeObjectArtCompiler.CavesCatalogFileName), Encoding.UTF8);
        Assert.True(NativeObjectCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        Assert.Equal(NativeObjectArtDefinitions.Vanilla.Select(v => v.Id), catalog!.Objects.Select(v => v.NativeObjectId));
        foreach (var definition in NativeObjectArtDefinitions.Vanilla) {
            Assert.True(catalog.TryGetObject(definition.Id, out _));
            Assert.True(catalog.TryResolveFrame(definition.Id, 1, out _));
            Assert.True(catalog.TryResolveFrame(definition.Id, (uint)definition.MinimumFrames, out _));
        }
        for (uint level = 9; level <= 12; level++) foreach (uint type in new uint[] { 74, 75 }) for (uint frame = 1; frame <= 4; frame++) foreach (var armed in new[] { false, true }) {
            var state = new ObjectSnapshot { EntityId = 100, LevelId = level, PositionX = 50, PositionY = 50,
                NativeObjectId = type, AnimationFrame = frame, TrapArmed = armed, NativeTrapInteractable = armed };
            Assert.True(AuthoritativeObjectSelector.HasAuthoritativeInteraction(state));
            Assert.True(NativeObjectPresentation.TryResolve(catalog, state, hash, level, out var resolved, out var diagnostic), diagnostic);
            Assert.Equal(frame, resolved!.NativeFrame); Assert.Equal(64, resolved.NativeWidth);
            var snapshot = new Snapshot { Players = { new PlayerSnapshot { EntityId = 7, LevelId = level, PositionX = 50, PositionY = 51 } }, Objects = { state } };
            Assert.Same(state, AuthoritativeObjectSelector.SelectAt(snapshot, 50, 50));
            Assert.Same(state, AuthoritativeObjectSelector.SelectFirst(snapshot));
            if (armed) {
                state.NativeChestInteractable = true; // A door can never acquire a chest's capability.
                Assert.False(AuthoritativeObjectSelector.HasAuthoritativeInteraction(state));
                Assert.Null(AuthoritativeObjectSelector.SelectAt(snapshot, 50, 50));
                Assert.False(NativeObjectPresentation.TryResolve(catalog, state, hash, level, out _, out _));
            }
        }
        File.Delete(Path.Combine(source, "objects/l3doors.cel"));
        var failed = Path.Combine(f.Root, "missing-caves-door");
        Assert.ThrowsAny<Exception>(() => NativeObjectArtCompiler.Import(new(source, f.TextDataRoot, [], failed), profiles));
        Assert.False(Directory.Exists(failed));
    }
}
