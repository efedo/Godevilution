using System.Buffers.Binary;
using System.Text.Json;
using System.Text.RegularExpressions;
using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Devilution.Tools.NativeItemArt;
using Devilution.Tools.NativeTownerArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeItemArtTests
{
    [Fact]
    public void ImportsEveryBaseDropAndNativeCursorInAllThreeFamiliesWithSafeRuntimeOnlyAtlases()
    {
        using var f = new ItemArtFixture(); var data = f.Import(); var catalog = Parse(data);
        Assert.Equal(2 * 35 * 3 + 168 * 3, data.Clips.Count);
        Assert.True(File.Exists(Path.Combine(f.Output, ".gdignore")));
        Assert.Equal(0, new FileInfo(Path.Combine(f.Output, ".gdignore")).Length);
        foreach (var level in new uint[] { 0, 1, 4, 5, 8 }) {
            Assert.True(catalog.SupportsBinding(ItemArtFixture.Hash, level));
            for (var drop = 0; drop < 35; drop++) {
                Assert.True(catalog.TryGetClip("drop", drop, ItemArtFixture.Hash, level, out var clip));
                Assert.Equal(f.Lengths[drop], clip.Frames.Count);
                Assert.All(clip.Frames, r => Assert.Equal((-48, 0), (r.AnchorX, r.AnchorY)));
                Assert.Equal([1], clip.Delays);
                Assert.True(catalog.TryGetClip("drop-outline", drop, ItemArtFixture.Hash, level, out var outline));
                Assert.Equal(clip.Frames.Count, outline.Frames.Count);
                Assert.All(outline.Frames, r => Assert.Equal((98, 3, -49, -1), (r.Width, r.Height, r.AnchorX, r.AnchorY)));
            }
            for (var cursor = 0; cursor < 168; cursor++) {
                Assert.True(catalog.TryGetClip("icon", cursor, ItemArtFixture.Hash, level, out var icon));
                Assert.Equal(32, Assert.Single(icon.Frames).Width);
                Assert.Equal((0, 0), (icon.Frames[0].AnchorX, icon.Frames[0].AnchorY));
                Assert.Equal(f.Mapping[cursor] < 35, catalog.TryGetClip("floor", cursor, ItemArtFixture.Hash, level, out _));
            }
        }
        foreach (var atlas in data.Atlases) Assert.True(NativeSpriteCatalog.ValidatePng(File.ReadAllBytes(Path.Combine(f.Output, atlas.Path)), atlas));
        var first = data.Clips.First(c => c.Kind == "icon" && c.Id == 0 && c.Location == "town").Frames[0];
        var sheet = data.Atlases.Single(a => a.Id == first.AtlasId);
        var pixels = NativeMonsterArtFixture.Png(File.ReadAllBytes(Path.Combine(f.Output, sheet.Path)));
        Assert.Equal(12, pixels.Rgba[(first.Y * pixels.Width + first.X) * 4]); // Native frame cursor + 11, not cursor itself.
    }
    [Theory]
    [InlineData("items/armor2.cel")] [InlineData("items/goldflip.cel")] [InlineData("items/flazstaf.cel")]
    [InlineData("data/inv/objcurs.cel")] [InlineData("levels/l1data/l1_1.pal")] [InlineData("levels/l2data/l2_1.pal")]
    public void MissingRequiredAssetsAbortPublicationAndRemoveStaging(string path)
    {
        using var f = new ItemArtFixture(); File.Delete(Path.Combine(f.Root, path));
        var ex = Assert.Throws<InvalidDataException>(() => f.Import()); Assert.Contains(path, ex.Message);
        Assert.False(Directory.Exists(f.Output)); Assert.Empty(Directory.EnumerateDirectories(f.Root, ".*.staging-*"));
    }
    [Theory]
    [InlineData("items/fbttle.cel")] [InlineData("data/inv/objcurs.cel")]
    public void MalformedAssetsCannotPublishReusablePartialPacks(string path)
    {
        using var f = new ItemArtFixture(); File.WriteAllBytes(Path.Combine(f.Root, path), [1, 2, 3]);
        Assert.Throws<InvalidDataException>(() => f.Import()); Assert.False(Directory.Exists(f.Output));
    }
    [Fact]
    public void NoProfileAndBadMetadataAreRefused()
    {
        using var f = new ItemArtFixture(); Assert.Throws<InvalidDataException>(() => NativeItemArtCompiler.Import(f.Options));
        File.WriteAllText(f.Source, "// missing arrays"); Assert.Throws<InvalidDataException>(() => f.Import());
    }
    [Fact]
    public void DropUsesAuthoritativeCursorNotBaseItemAndRestsWithoutRestartOnNewSnapshots()
    {
        var catalog = Parse(ItemArtFixture.PresentationData()); var projector = new NativeItemPresentation();
        var item = new WorldItemSnapshot { EntityId = 9, ItemSeed = 44, LevelId = 1,
            State = new() { NativeCursorGraphic = 5, ItemIndex = 99, UniqueId = 7, Magical = 2 } };
        projector.ObserveSnapshot(Array.Empty<WorldItemSnapshot>(), 1, 99);
        projector.ObserveSnapshot(new[] { item }, 1, 100);
        Assert.True(projector.TryFloor(catalog, item, ItemArtFixture.Hash, 1, 100, out var frame)); Assert.Equal(0, frame.Region.Frame);
        Assert.True(projector.TryFloor(catalog, item, ItemArtFixture.Hash, 1, 101.9, out frame)); Assert.Equal(1, frame.Region.Frame);
        projector.ObserveSnapshot(new[] { item.Clone() }, 1, 102);
        Assert.True(projector.TryFloor(catalog, item, ItemArtFixture.Hash, 1, 500, out frame)); Assert.Equal(2, frame.Region.Frame);
        projector.ObserveSnapshot(Array.Empty<WorldItemSnapshot>(), 1, 501);
        projector.ObserveSnapshot(new[] { item }, 1, 502);
        Assert.True(projector.TryFloor(catalog, item, ItemArtFixture.Hash, 1, 502, out frame)); Assert.Equal(0, frame.Region.Frame);
    }
    [Theory]
    [InlineData(4)] [InlineData(5)] [InlineData(6)]
    public void GoldSizeIsAuthoritativeForIconsAndSharesTheNativeFloorFlip(int cursor)
    {
        var catalog = Parse(ItemArtFixture.PresentationData()); var item = new ItemStateSnapshot { NativeCursorGraphic = cursor, Value = 1 };
        Assert.True(NativeItemPresentation.TryIcon(catalog, item, ItemArtFixture.Hash, 1, out var icon)); Assert.Equal(cursor, icon.Clip.Id);
        Assert.True(catalog.TryGetClip("floor", cursor, ItemArtFixture.Hash, 1, out var floor)); Assert.Equal(4, floor.Id);
    }
    [Fact]
    public void UniqueOverrideIconMissingCursorTypeAndWrongBindingUseExplicitFallback()
    {
        var catalog = Parse(ItemArtFixture.PresentationData());
        Assert.True(NativeItemPresentation.TryIcon(catalog, new() { NativeCursorGraphic = 6, ItemIndex = 4, UniqueId = 9 }, ItemArtFixture.Hash, 1, out var selected));
        Assert.Equal(6, selected.Clip.Id);
        Assert.False(NativeItemPresentation.TryIcon(catalog, new() { ItemIndex = 4 }, ItemArtFixture.Hash, 1, out _));
        Assert.False(NativeItemPresentation.TryIcon(catalog, new() { NativeCursorGraphic = 10000 }, ItemArtFixture.Hash, 1, out _));
        Assert.False(NativeItemPresentation.TryIcon(catalog, new() { NativeCursorGraphic = 4 }, new string('b', 64), 1, out _));
        Assert.False(NativeItemPresentation.TryIcon(null, new() { NativeCursorGraphic = 4 }, ItemArtFixture.Hash, 1, out _));
    }
    [Fact]
    public void CatalogRejectsIdentityDamageDuplicatePropertiesAndOutOfAtlasRegions()
    {
        var data = ItemArtFixture.PresentationData();
        Assert.False(NativeSpriteCatalog.TryParse(JsonSerializer.Serialize(data with { PackId = "wrong" }, NativeSpriteCatalogFormat.Json), "items", out _, out _));
        var clips = data.Clips.ToArray(); clips[0] = clips[0] with { Frames = [clips[0].Frames[0] with { X = int.MaxValue }] };
        Assert.False(NativeSpriteCatalog.TryParse(Serialize(data with { Clips = clips }), "items", out _, out _));
        var json = Serialize(data).Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1", StringComparison.Ordinal);
        Assert.False(NativeSpriteCatalog.TryParse(json, "items", out _, out _));
    }
    [Fact]
    public void ContinuousEvidenceRejectsTransientFallbackEvenAfterSuccessfulDrawAndIgnoresOffscreenMarkers()
    {
        var evidence = new NativeSpriteJourneyEvidence("item");
        Assert.Contains("No native item draws", Assert.Throws<InvalidOperationException>(() => evidence.Capture(requireAny: true)).Message);
        evidence.Observe(new[] { new NativeSpriteDrawObservation(1, 9, 1, 5, false, false, "offscreen") });
        evidence.Observe(new[] { new NativeSpriteDrawObservation(2, 9, 1, 5, true, true, null) });
        Assert.Equal(1, Assert.Single(evidence.Capture()).NativeDraws);
        evidence.Observe(new[] { new NativeSpriteDrawObservation(3, 9, 1, 5, false, true, "missing") });
        Assert.Contains("entity 9", Assert.Throws<InvalidOperationException>(evidence.ThrowIfFailed).Message);
        var icons = new NativeSpriteJourneyEvidence("item"); icons.Observe([], "missing icon");
        Assert.Contains("missing icon", Assert.Throws<InvalidOperationException>(icons.ThrowIfFailed).Message);
    }
    [Fact]
    public void FloorAndIconSelectionAllocateNothingPerFrame()
    {
        var catalog = Parse(ItemArtFixture.PresentationData()); var presentation = new NativeItemPresentation();
        var item = new WorldItemSnapshot { EntityId = 1, ItemSeed = 1, LevelId = 1, State = new() { NativeCursorGraphic = 4 } };
        presentation.ObserveSnapshot(new[] { item }, 1, 0);
        void Draw() { for (var i = 0; i < 10000; i++) { presentation.TryFloor(catalog, item, ItemArtFixture.Hash, 1, i, out _); NativeItemPresentation.TryIcon(catalog, item.State, ItemArtFixture.Hash, 1, out _); } }
        Draw(); var before = GC.GetAllocatedBytesForCurrentThread(); Draw(); Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 256);
    }
    [Fact]
    public void VariableWidthCelListSharesRleOrientationAndRejectsTruncationAndOversizedDirectories()
    {
        var bytes = ItemArtFixture.Cel(new[] { 2, 3 }); var frames = NativeTownerCelDecoder.DecodeList(bytes, new[] { 2, 3 });
        Assert.Equal([2, 3], frames.Select(f => f.Width)); Assert.Equal([1, 2], frames.Select(f => (int)f.Indices[0]));
        Assert.Throws<InvalidDataException>(() => NativeTownerCelDecoder.DecodeList(bytes.AsSpan(0, bytes.Length - 1), new[] { 2, 3 }));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), uint.MaxValue);
        Assert.Throws<InvalidDataException>(() => NativeTownerCelDecoder.DecodeList(bytes, new[] { 2, 3 }));
    }
    [Fact]
    public void HeldCursorUsesSelectionUntilServerHandTakesOverAndNeverShowsConsumedOrMismatchedItem()
    {
        Assert.Equal((-14, -42), NativeItemPresentation.CursorOffset(28, 84));
        Assert.Equal((-11, -13), NativeItemPresentation.CursorOffset(23, 27));
        var p = new PlayerSnapshot { StashOpen = true };
        p.Inventory.Add(new ItemSnapshot { State = new() { NativeCursorGraphic = 4, StableItemId = 8 } });
        var r = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 0, StableItemId = 8 };
        Assert.Same(p.Inventory[0].State, NativeItemPresentation.HeldIconState(p, r));
        p.HeldItem = new ItemSnapshot { State = new() { NativeCursorGraphic = 6 } };
        Assert.Same(p.HeldItem.State, NativeItemPresentation.HeldIconState(p, r)); p.HeldItem = null;
        r.StableItemId = 9; Assert.Null(NativeItemPresentation.HeldIconState(p, r));
        p.Inventory.Clear(); Assert.Null(NativeItemPresentation.HeldIconState(p, r));
        Assert.Null(NativeItemPresentation.HeldIconState(null, r));
    }
    [Fact]
    public void NativeMagicRockLoopsItsTenFloorFrames()
    {
        var data = ItemArtFixture.PresentationData();
        var frames = Enumerable.Range(0, 20).Select(i => new NativeSpriteFrame(0, i, 0, i * 96, 0, 96, 1, -48, 0)).ToArray();
        data = data with { Atlases = [data.Atlases[0] with { Width = 1920 }], Clips = [new("drop", 9, "cathedral", [1], "opaque", frames)],
            Aliases = [new("floor", 76, "drop", 9)] };
        var catalog = Parse(data); var presentation = new NativeItemPresentation();
        var item = new WorldItemSnapshot { EntityId = 1, State = new() { NativeCursorGraphic = 76 } };
        presentation.ObserveSnapshot(new[] { item }, 1, 100);
        Assert.True(presentation.TryFloor(catalog, item, ItemArtFixture.Hash, 1, 119, out var f)); Assert.Equal(9, f.Region.Frame);
        Assert.True(presentation.TryFloor(catalog, item, ItemArtFixture.Hash, 1, 120, out f)); Assert.Equal(0, f.Region.Frame);
    }
    [Fact]
    public void ExistingFloorItemsRestOnEntryRevisitAndFreshHostResumeWhileOnlyNewDropsAnimate()
    {
        var data = ItemArtFixture.PresentationData();
        var catalog = Parse(data with { ProfileBindings = [new(ItemArtFixture.Hash, 1, "cathedral"), new(ItemArtFixture.Hash, 2, "cathedral")] });
        var presentation = new NativeItemPresentation();
        var item = new WorldItemSnapshot { EntityId = 1, ItemSeed = 7, LevelId = 1, State = new() { NativeCursorGraphic = 4 } };
        void Frame(int expected, double tick) {
            Assert.True(presentation.TryFloor(catalog, item, ItemArtFixture.Hash, 1, tick, out var frame)); Assert.Equal(expected, frame.Region.Frame);
        }
        presentation.ObserveSnapshot([item], 1, 100); Frame(2, 100); // Pre-existing on first admission.
        presentation.ObserveSnapshot([], 2, 200);
        presentation.ObserveSnapshot([item], 1, 300); Frame(2, 300); // Revisit never replays a drop.
        presentation.Reset(); presentation.ObserveSnapshot([item.Clone()], 1, 400); Frame(2, 400); // New host/session.
        presentation.ObserveSnapshot([], 1, 401);
        presentation.ObserveSnapshot([item], 1, 402); Frame(0, 402); Frame(1, 403); Frame(2, 404);
        presentation.Reset(); Frame(2, 500); // Drawing before an admission also starts at rest.
    }
    [Fact]
    public void OrdinaryNativeItemDrawsBeforeThePlayerAndMonsterInItsCell()
    {
        var world = new Devilution.Client.WorldPresentation();
        var view = NativeSceneViewport.Create(808, 520, 112, 112, 50, 50);
        world.BeginRetainedPlayerTest(new() { EntityId = 1, PositionX = 50, PositionY = 50 }, new(50, 50), view);
        var anchor = view.CellBottomAnchor(50, 50);
        world.AddRetainedRemoteTestActor(2, true, new((float)anchor.X, (float)anchor.Y), 50, 50);
        world.AddRetainedItemTestActor(new() { EntityId = 99, PositionX = 50, PositionY = 50 });
        Assert.Equal([99U, 1U, 2U], world.RetainedTestOrder(50, 50));
    }
    internal static string Serialize(NativeSpriteCatalogData data) => JsonSerializer.Serialize(data with { PackId = NativeSpriteCatalogFormat.PackId(data) }, NativeSpriteCatalogFormat.Json);
    internal static NativeSpriteCatalog Parse(NativeSpriteCatalogData data) { Assert.True(NativeSpriteCatalog.TryParse(Serialize(data), data.PackKind, out var catalog, out var error), error); return catalog!; }
}

internal sealed class ItemArtFixture : IDisposable
{
    internal static readonly string Hash = new('a', 64);
    internal string Root { get; } = Directory.CreateTempSubdirectory("native-item-art-").FullName;
    internal string Output => Path.Combine(Root, "output");
    internal string Source => Path.Combine(Root, "items.cpp");
    internal int[] Lengths { get; }
    internal int[] Mapping { get; }
    internal NativeItemImportOptions Options => new(Root, Source, Path.Combine(Root, "widths.txt"), [], Output);
    internal static NativeSpriteBinding[] Bindings => Enumerable.Range(0, 9).Select(l => new NativeSpriteBinding(Hash, (uint)l, NativeSpriteCatalog.Location((uint)l))).ToArray();
    internal ItemArtFixture()
    {
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "AGENTS.md"))) repo = repo.Parent;
        var source = File.ReadAllText(Path.Combine(repo!.FullName, "legacy-native/game/items/items.cpp")); File.WriteAllText(Source, source);
        string Array(string name) => Regex.Match(source, @"\b" + name + @"\s*\[[^\]]*\]\s*=\s*\{([^}]+)", RegexOptions.Singleline).Groups[1].Value;
        Lengths = Regex.Matches(Array("ItemAnimLs"), @"\d+").Select(m => int.Parse(m.Value)).ToArray();
        Mapping = Regex.Matches(Array("ItemCAnimTbl"), @"\d+").Select(m => int.Parse(m.Value)).ToArray();
        var names = Regex.Matches(Array("ItemDropNames"), "\"([a-z0-9]+)\"").Select(m => m.Groups[1].Value).ToArray();
        for (var i = 0; i < 35; i++) Write($"items/{names[i]}.cel", Cel(Enumerable.Repeat(96, Lengths[i]).ToArray()));
        File.WriteAllLines(Options.CursorWidthsFile, Enumerable.Repeat("32", 179)); Write("data/inv/objcurs.cel", Cel(Enumerable.Repeat(32, 179).ToArray()));
        foreach (var path in new[] { "levels/towndata/town.pal", "levels/l1data/l1_1.pal", "levels/l2data/l2_1.pal" }) {
            var palette = new byte[768]; for (var i = 0; i < 256; i++) palette[i * 3] = (byte)i; Write(path, palette);
        }
    }
    internal NativeSpriteCatalogData Import() { NativeItemArtCompiler.Import(Options, Bindings); return JsonSerializer.Deserialize<NativeSpriteCatalogData>(File.ReadAllText(Path.Combine(Output, NativeItemArtCompiler.CatalogFileName)), NativeSpriteCatalogFormat.Json)!; }
    internal void Write(string path, byte[] bytes) { var file = Path.Combine(Root, path); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllBytes(file, bytes); }
    internal static byte[] Cel(IReadOnlyList<int> widths)
    {
        var header = (widths.Count + 2) * 4; using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
        writer.Write(widths.Count); var offset = header;
        foreach (var w in widths) { writer.Write(offset); offset += w + (w + 126) / 127; }
        writer.Write(offset);
        for (var i = 0; i < widths.Count; i++) for (var x = 0; x < widths[i];) {
            var run = Math.Min(127, widths[i] - x); writer.Write((byte)run); for (var j = 0; j < run; j++) writer.Write((byte)(i + 1)); x += run;
        }
        return stream.ToArray();
    }
    internal static NativeSpriteCatalogData PresentationData()
    {
        var atlas = new NativeSpriteAtlas(0, "sprites/0.png", 288, 1, new string('f', 64));
        var frames = Enumerable.Range(0, 3).Select(f => new NativeSpriteFrame(0, f, 0, 96 * f, 0, 96, 1, -48, 0)).ToArray();
        var clips = new List<NativeSpriteClip> { new("drop", 4, "cathedral", [1], "opaque", frames) };
        for (var i = 4; i <= 6; i++) clips.Add(new("icon", i, "cathedral", [0], "opaque", [new(0, 0, 0, 0, 0, 32, 1, 0, 0)]));
        return new(1, "", "items", [new(Hash, 1, "cathedral")], [], [atlas], clips,
            Enumerable.Range(4, 3).Select(i => new NativeSpriteAlias("floor", i, "drop", 4)).ToArray());
    }
    public void Dispose() => Directory.Delete(Root, true);
}
