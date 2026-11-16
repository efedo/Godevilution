using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeObjectArt;
using Devilution.Tools.NativePlayerArt;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeObjectCoverageTests
{
    [Fact]
    public void EveryRenderableVanillaRowAndDunMappingResolvesOnAllEightFloorsWithCanonicalMetadataAndNativeOffsets()
    {
        using var fixture = new NativeObjectArtImporterTests.NativeObjectProfileFixture();
        var source = Path.Combine(fixture.Root, "source");
        NativeObjectArtImporterTests.WriteSyntheticOriginalFiles(source);
        NativeObjectArtImporterTests.WriteSyntheticCatacombsFiles(source);
        var loaded = NativePlayerArtProfiles.LoadDirectories([fixture.ProfileDirectory]);
        var hash = Assert.Single(loaded.ContentManifestHashes);
        var profiles = new NativePlayerArtProfileSet(loaded.ContentManifestHashes, Enumerable.Range(1, 8)
            .Select(level => new NativePlayerArtLevelBinding(hash, (uint)level, level <= 4 ? "cathedral" : "catacombs")).ToArray());
        var output = Path.Combine(fixture.Root, "expanded");
        NativeObjectArtCompiler.Import(new(source, fixture.TextDataRoot, [fixture.ProfileDirectory], output), profiles);
        var repo = NativeObjectArtImporterTests.FindRepositoryRoot();
        var rows = File.ReadAllLines(Path.Combine(repo, "assets/txtdata/objects/objdat.tsv")).Skip(1).Take(99).Select(line => line.Split('\t')).ToArray();
        var expectedIds = rows.Select((row, id) => (row, id)).Where(value => int.Parse(value.row[10]) != 0).Select(value => (uint)value.id).ToArray();
        Assert.Equal(92, expectedIds.Length);
        Assert.Equal(new[] { 8, 10, 15, 16, 17, 18, 19 }, rows.Select((row, id) => (row, id)).Where(value => int.Parse(value.row[10]) == 0).Select(value => value.id));
        foreach (var file in new[] { NativeObjectArtCompiler.CatalogFileName, NativeObjectArtCompiler.CatacombsCatalogFileName }) {
            var json = File.ReadAllText(Path.Combine(output, file));
            Assert.Equal(2, JsonNode.Parse(json)!["schemaVersion"]!.GetValue<int>());
            Assert.True(NativeObjectCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
            Assert.Equal(expectedIds, catalog!.Objects.Select(value => value.NativeObjectId).Order());
            Assert.Equal(53, catalog.Sprites.Count);
            foreach (var value in catalog.Objects) {
                var row = rows[value.NativeObjectId];
                Assert.Equal((int.Parse(row[8]), int.Parse(row[9]), int.Parse(row[10]), row[7].Split(',').Contains("Animated")),
                    (value.AnimDelay, value.AnimLen, value.AnimWidth, value.Animated));
                Assert.True(catalog.TryGetSprite(value.SpriteId, out var sprite));
                Assert.Equal($"objects/{row[1]}.cel", sprite.SourcePath);
                if (value.Animated && value.AnimLen > 0) {
                    var binding = catalog.ProfileBindings[0];
                    var state = new ObjectSnapshot { EntityId = 8, LevelId = binding.LevelId, NativeObjectId = value.NativeObjectId, AnimationFrame = 1,
                        NativeAnimation = new() { Frame = 1, Counter = (uint)Math.Max(0, value.AnimDelay - 1), Delay = (uint)value.AnimDelay, Length = (uint)value.AnimLen } };
                    var clock = new NativeObjectAnimationClock();
                    Assert.True(NativeObjectPresentation.TryResolve(catalog, state, hash, binding.LevelId, 100, 101, clock, out var advanced, out var error), error);
                    Assert.Equal(2U, advanced!.NativeFrame);
                    Assert.Equal(advanced, ResolveLate());
                    state.NativeAnimation.Length = (uint)sprite.SourceFrameCount + 1;
                    Assert.False(NativeObjectPresentation.TryResolve(catalog, state, hash, binding.LevelId, 100, 101, clock, out _, out _));
                    NativeObjectFrame ResolveLate() {
                        Assert.True(NativeObjectPresentation.TryResolve(catalog, state, hash, binding.LevelId, 100, 101,
                            new NativeObjectAnimationClock(), out var frame, out var diagnostic), diagnostic);
                        return frame!;
                    }
                }
                foreach (var binding in catalog.ProfileBindings) {
                    // Typed doors are already covered by the existing authoritative-door tests.
                    if (value.NativeObjectId is 1 or 2 or 42 or 43) continue;
                    for (uint frame = 1; frame <= sprite.SourceFrameCount; frame++) {
                        var state = new ObjectSnapshot { EntityId = 7, LevelId = binding.LevelId, NativeObjectId = value.NativeObjectId, AnimationFrame = frame };
                        Assert.True(NativeObjectPresentation.TryResolve(catalog, state, hash, binding.LevelId, out var drawn, out var diagnostic), diagnostic);
                        var bounds = NativeObjectPlacement.ResolveBounds(100, 200, drawn!);
                        Assert.Equal(100 - value.AnimWidth / 2d, bounds.X);
                        Assert.Equal(200 - drawn!.Height + 1, bounds.Y);
                        Assert.Equal(frame, drawn.NativeFrame);
                        Assert.True(catalog.TryResolveFrame(value.NativeObjectId, frame, out var cached)); Assert.Same(drawn, cached);
                    }
                }
            }
            // Native DUNs can refer to quest/theme objects irrespective of objdat min/max level filters.
            var native = File.ReadAllText(Path.Combine(repo, "legacy-native/tables/objdat.cpp"));
            var conversion = native.Split("const _object_id ObjTypeConv[] = {")[1].Split("};")[0];
            foreach (var symbol in Regex.Matches(conversion, @"\bOBJ_\w+\b").Select(match => match.Value).Distinct()) {
                var id = Array.FindIndex(rows, row => row[0] == symbol);
                if (id >= 0 && int.Parse(rows[id][10]) != 0) Assert.True(catalog.TryGetObject((uint)id, out _), symbol);
            }
            Assert.True(File.Exists(Path.Combine(output, ".gdignore")));
            Assert.Empty(File.ReadAllText(Path.Combine(output, ".gdignore")));
            Assert.False(catalog.TryGetObject(99, out _));
            var missing = JsonNode.Parse(json)!; missing["objects"]!.AsArray().RemoveAt(0);
            missing["packId"] = NativeObjectCatalog.CalculatePackId(missing.ToJsonString());
            Assert.False(NativeObjectCatalog.TryParse(missing.ToJsonString(), out _, out _));
        }
    }

    [Theory]
    [InlineData("l1braz", false)] [InlineData("wtorch1", false)] [InlineData("book1", false)]
    [InlineData("l1braz", true)] [InlineData("wtorch1", true)] [InlineData("book1", true)]
    public void MissingOrTruncatedNewRequiredSheetsAbortPublication(string stem, bool truncated)
    {
        using var f = new NativeObjectArtImporterTests.NativeObjectProfileFixture(); var source = Path.Combine(f.Root, "source");
        NativeObjectArtImporterTests.WriteSyntheticOriginalFiles(source);
        var row = NativeObjectArtDefinitions.Vanilla.First(value => value.Stem == stem);
        var frames = NativeObjectArtDefinitions.Vanilla.Where(value => value.Stem == stem).Max(value => value.MinimumFrames);
        var path = Path.Combine(source, "objects", stem + ".cel");
        if (truncated) File.WriteAllBytes(path, NativeObjectArtImporterTests.BuildCel(row.Width, frames - 1)); else File.Delete(path);
        var output = Path.Combine(f.Root, "rejected");
        var error = truncated
            ? Assert.Throws<InvalidDataException>(() => NativeObjectArtCompiler.Import(new(source, f.TextDataRoot, [f.ProfileDirectory], output)))
            : (Exception)Assert.Throws<FileNotFoundException>(() => NativeObjectArtCompiler.Import(new(source, f.TextDataRoot, [f.ProfileDirectory], output)));
        Assert.Contains(stem, error.Message); Assert.False(Directory.Exists(output));
        Assert.Empty(Directory.EnumerateDirectories(f.Root, ".rejected.staging-*"));
    }

    [Fact]
    public void ExpandedObjectsUseEveryNativeStaticLightAndActorShadingRule()
    {
        Assert.Equal(3, NativeDungeonLightSources.ObjectRadius(87));
        foreach (var id in new uint[] { 0, 3, 9, 26, 65, 91 }) Assert.Equal(5, NativeDungeonLightSources.ObjectRadius(id));
        foreach (var id in new uint[] { 44, 45, 46, 47 }) Assert.Equal(8, NativeDungeonLightSources.ObjectRadius(id));
        foreach (var value in NativeObjectArtDefinitions.Vanilla) {
            var row = File.ReadLines(Path.Combine(NativeObjectArtImporterTests.FindRepositoryRoot(), "assets/txtdata/objects/objdat.tsv")).Skip((int)value.Id + 1).First().Split('\t');
            Assert.Equal(!row[7].Split(',').Contains("Light"), NativeActorLighting.Object(value.Id).FullBright);
        }
    }
}
