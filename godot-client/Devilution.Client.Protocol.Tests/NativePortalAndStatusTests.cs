using System.Text.Json;
using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Devilution.Protocol;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativePortalAndStatusTests
{
    private static NativeSpriteCatalog Catalog(NativeSpriteCatalogData data) {
        data = data with { PackId = NativeSpriteCatalogFormat.PackId(data) };
        Assert.True(NativeSpriteCatalog.TryParse(JsonSerializer.Serialize(data, NativeSpriteCatalogFormat.Json), "missiles", out var c, out var error), error);
        return c!;
    }
    [Fact]
    public void SetupMissilePackContainsBothPortalGroupsAndNativeManaShieldWithTheirRealAnchors()
    {
        using var f = new MissileArtFixture(); var c = Catalog(f.Import());
        foreach (var level in new uint[] { 0, 1, 5 }) {
            foreach (var graphic in new[] { 6, 38 })
                for (var group = 0; group < 2; group++)
                    for (var frame = 0; frame < 16; frame++) {
                        Assert.True(NativePortalPresentation.TryFrame(c, graphic, ItemArtFixture.Hash, level, group, frame, out var s));
                        Assert.Equal((-48, 0, "opaque"), (s.Region.AnchorX, s.Region.AnchorY, s.Clip.Blend));
                    }
            Assert.True(NativePlayerStatusPresentation.TryResolve(c, false, ItemArtFixture.Hash, level, out var shield));
            Assert.Equal((9, 0, -48), (shield.Clip.Id, shield.Region.Frame, shield.Region.AnchorX));
        }
        Assert.False(NativePlayerStatusPresentation.EtherealizeHasGraphic);
        Assert.Equal(16, NativePlayerStatusPresentation.ReflectVerticalOffset);
    }
    [Fact]
    public void OwnedPortalOpensOnceAndKeepsLoopingAcrossIdleAdmissionsAndFreshHost()
    {
        using var f = new MissileArtFixture(); var c = Catalog(f.Import()); var p = Portal(); var clock = new NativePortalPresentation();
        for (uint i = 0; i < 16; i++) {
            p.RemainingTicks = 100 - i;
            Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 1, 100 + i, 100 + i, out var s));
            Assert.Equal((0, (int)i), (s.Region.Direction, s.Region.Frame));
        }
        p.RemainingTicks = 84;
        Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 1, 116, 116, out var idle));
        Assert.Equal((1, 1), (idle.Region.Direction, idle.Region.Frame));
        p.RemainingTicks = 1;
        var seen = new HashSet<int>();
        for (ulong tick = 199; tick < 260; tick++) {
            Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 1, tick, tick, out var s));
            seen.Add(s.Region.Frame); Assert.Equal(1, s.Region.Direction);
            Assert.Equal((int)((tick - 116 + 1) % 16), s.Region.Frame);
        }
        Assert.Equal(16, seen.Count);
        clock.Reset(); Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 1, 260, 260, out var resumed));
        Assert.Equal((1, 0), (resumed.Region.Direction, resumed.Region.Frame));
        // Warm tiered JIT and the frozen lookup before measuring steady drawing.
        for (var i = 0; i < 30000; i++) clock.TryResolve(c, p, ItemArtFixture.Hash, 1, 260, 261, out _);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++) clock.TryResolve(c, p, ItemArtFixture.Hash, 1, 260, 261, out _);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - bytes, 0, 128);
        clock.Reset(); p.RemainingTicks = 100;
        Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 0, 300, 300, out var town));
        Assert.Equal((1, 0), (town.Region.Direction, town.Region.Frame));
        Assert.False(clock.TryResolve(c, new PortalSnapshot { PortalId = 5, SourceLevelId = 1 }, ItemArtFixture.Hash, 1, 260, 260, out _));
    }
    [Fact]
    public void BetrayerWarpOpensRedArtOnlyWhenAuthorityMakesTheRouteAvailable()
    {
        using var fixture = new MissileArtFixture();
        var catalog = Catalog(fixture.Import());
        var clock = new NativePortalPresentation();
        var snapshot = new Snapshot { Tick = 300 };
        var level = new LevelGeometrySnapshot { LevelId = 15 };
        var warp = new WarpTriggerSnapshot { WarpId = NativeSetLevelPresentation.BetrayerEntrance };
        snapshot.LevelGeometry.Add(level);
        level.WarpTriggers.Add(warp);
        clock.Observe(snapshot, 15);
        Assert.False(clock.TryResolveBetrayer(catalog, warp, ItemArtFixture.Hash, 1, 300, 300, out _));
        warp.Available = true;
        snapshot.Tick = 310;
        clock.Observe(snapshot, 15);
        Assert.True(clock.TryResolveBetrayer(catalog, warp, ItemArtFixture.Hash, 1, 310, 310, out var opening));
        Assert.Equal((38, 0, 0), (opening.Clip.Id, opening.Region.Direction, opening.Region.Frame));
        Assert.Equal(1, clock.BetrayerRadius(warp.WarpId, 310, 310));
        snapshot.Tick = 326;
        clock.Observe(snapshot, 15);
        Assert.True(clock.TryResolveBetrayer(catalog, warp, ItemArtFixture.Hash, 1, 326, 326, out var loop));
        Assert.Equal((1, 1), (loop.Region.Direction, loop.Region.Frame));
        Assert.Equal(15, clock.BetrayerRadius(warp.WarpId, 326, 326));
        warp.Available = false;
        clock.Observe(snapshot, 15);
        Assert.False(clock.TryResolveBetrayer(catalog, warp, ItemArtFixture.Hash, 1, 326, 326, out _));
    }

    [Fact]
    public void MissingWrongBindingsAndMalformedPortalListsFallBack()
    {
        var p = Portal(); var c = Catalog(MissileArtFixture.PresentationData()); var clock = new NativePortalPresentation();
        Assert.False(clock.TryResolve(null, p, ItemArtFixture.Hash, 1, 100, 100, out _));
        Assert.False(clock.TryResolve(c, p, new string('b', 64), 1, 100, 100, out _));
        Assert.False(clock.TryResolve(c, p, ItemArtFixture.Hash, 5, 100, 100, out _));
        Assert.False(NativePlayerStatusPresentation.TryResolve(c, true, ItemArtFixture.Hash, 1, out _));
        var malformed = MissileArtFixture.PresentationData();
        malformed = malformed with { Clips = [malformed.Clips[0] with { Id = 6 }] };
        Assert.False(clock.TryResolve(Catalog(malformed), p, ItemArtFixture.Hash, 1, 100, 100, out _));
    }
    [Theory]
    [InlineData("missiles/portal1.cl2")] [InlineData("missiles/portal2.cl2")]
    [InlineData("missiles/rportal1.cl2")] [InlineData("missiles/rportal2.cl2")] [InlineData("missiles/manashld.cl2")]
    public void RequiredPortalAndManaShieldSourcesCannotPublishIncompletePacks(string source)
    {
        using var f = new MissileArtFixture(); File.Delete(Path.Combine(f.Root, source));
        Assert.Throws<InvalidDataException>(() => f.Import()); Assert.False(Directory.Exists(f.Output));
    }
    [Fact]
    public void OptionalLicensedReflectArtUsesItsOwnNativeWidthAndMalformedArtCannotPublish()
    {
        using var f = new MissileArtFixture(); f.Write("missiles/reflect.cl2", MissileArtFixture.List(160, 1));
        var c = Catalog(f.Import());
        Assert.True(NativePlayerStatusPresentation.TryResolve(c, true, ItemArtFixture.Hash, 1, out var s));
        Assert.Equal((-96, 160, 0), (s.Region.AnchorX, s.Region.Width, s.Region.Frame));
        using var bad = new MissileArtFixture(); bad.Write("missiles/reflect.cl2", new byte[12]);
        Assert.Throws<InvalidDataException>(() => bad.Import()); Assert.False(Directory.Exists(bad.Output));
    }
    [Fact]
    public void InstalledCompanionArchiveProvidesTheReflectIconWithoutChangingBaseGraphics()
    {
        using var f = new MissileArtFixture();
        var child = Path.Combine(f.Root, "hellfire"); Directory.CreateDirectory(child);
        var bytes = MissileArtFixture.List(160, 1);
        var archivePath = new TestArchiveBuilder().AddStored("missiles\\reflect.cl2", bytes, singleUnit: true).WriteTo(child, "hellfire.mpq");
        Assert.Equal(archivePath, Devilution.Tools.NativeMissileArt.NativeMissileArtCompiler.FindPlayerStatusArchive(Path.Combine(f.Root, "DIABDAT.MPQ")));
        using var archive = Godevilution.Tools.Archive.MpqArchive.Open(archivePath);
        Devilution.Tools.NativeMissileArt.NativeMissileArtCompiler.Import(new(f.Root, f.Metadata, [], f.Output,
            PlayerStatusArchive: new Godevilution.Tools.Archive.NativeArchiveSource(archive)), ItemArtFixture.Bindings);
        var data = JsonSerializer.Deserialize<NativeSpriteCatalogData>(File.ReadAllText(Path.Combine(f.Output, "native-missile-catalog.json")), NativeSpriteCatalogFormat.Json)!;
        Assert.Contains(data.Sources, source => source.Path == "missiles/reflect.cl2" && source.Sha256 == NativeSpriteCatalogFormat.Sha256(bytes));
        Assert.True(NativePlayerStatusPresentation.TryResolve(Catalog(data), true, ItemArtFixture.Hash, 1, out _));
        Assert.True(NativePlayerStatusPresentation.TryResolve(Catalog(data), false, ItemArtFixture.Hash, 1, out _));
    }
    [Theory]
    [InlineData(100U)] [InlineData(1U)]
    public void PortalCreatedWhileTheViewerStaysInTownOpensButEntryAndResumeRemainIdle(uint remaining)
    {
        using var f = new MissileArtFixture(); var c = Catalog(f.Import()); var clock = new NativePortalPresentation();
        var state = new Snapshot { Tick = 100 }; clock.Observe(state, 0);
        var p = Portal(); p.RemainingTicks = remaining; state.Portals.Add(p); state.Tick = 110; clock.Observe(state, 0);
        for (ulong elapsed = 0; elapsed < 48; elapsed++) {
            state.Tick = 110 + elapsed; clock.Observe(state, 0);
            Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 0, state.Tick, state.Tick, out var selected));
            Assert.Equal(elapsed < 16 ? (0, (int)elapsed) : (1, (int)((elapsed - 16 + 1) % 16)),
                (selected.Region.Direction, selected.Region.Frame));
        }
        clock.Reset(); clock.Observe(state, 0);
        Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 0, state.Tick, state.Tick, out var resumed));
        Assert.Equal((1, 0), (resumed.Region.Direction, resumed.Region.Frame));
        clock.Observe(state, 1);
        Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 1, state.Tick, state.Tick, out var entered));
        Assert.Equal((1, 0), (entered.Region.Direction, entered.Region.Frame));
        state.Portals.Clear(); state.Tick++; clock.Observe(state, 0);
        state.Portals.Add(p); state.Tick++; clock.Observe(state, 0);
        Assert.True(clock.TryResolve(c, p, ItemArtFixture.Hash, 0, state.Tick, state.Tick, out var replacement));
        Assert.Equal((0, 0), (replacement.Region.Direction, replacement.Region.Frame));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void RemoteInfravisionStatusIconsUseTheExactNativeTranslationPixels(bool reflect)
    {
        using var f = new MissileArtFixture();
        f.Write("missiles/reflect.cl2", MissileArtFixture.List(160, 1));
        var trn = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(); trn[1] = 42;
        f.Write("plrgfx/infra.trn", trn); var data = f.Import(); var c = Catalog(data);
        Assert.True(NativePlayerStatusPresentation.UseInfravision(false, true, 9));
        Assert.False(NativePlayerStatusPresentation.UseInfravision(true, true, 15));
        Assert.False(NativePlayerStatusPresentation.UseInfravision(false, true, 8));
        Assert.False(NativePlayerStatusPresentation.UseInfravision(false, false, 15));
        Assert.True(NativePlayerStatusPresentation.UseInfravision(false, false, 0, tileLit: false));
        foreach (var level in new uint[] { 0, 1, 5 }) {
            Assert.True(NativePlayerStatusPresentation.TryResolve(c, reflect, ItemArtFixture.Hash, level, out var translated, infravision: true));
            Assert.Equal("player-status-infra", translated.Clip.Kind);
            var r = translated.Region; var atlas = data.Atlases.Single(a => a.Id == r.AtlasId);
            var png = NativeMonsterArtFixture.Png(File.ReadAllBytes(Path.Combine(f.Output, atlas.Path)));
            Assert.Equal(42, png.Rgba[(r.Y * png.Width + r.X) * 4]);
            Assert.True(NativePlayerStatusPresentation.TryResolve(c, reflect, ItemArtFixture.Hash, level, out var normal));
            Assert.NotEqual(translated.Region.AtlasId, normal.Region.AtlasId);
        }
    }

    [Theory]
    [InlineData(0)] [InlineData(255)]
    public void MissingOrMalformedInfravisionTranslationCannotPublishAReusablePack(int length)
    {
        using var f = new MissileArtFixture(); var file = Path.Combine(f.Root, "plrgfx/infra.trn");
        if (length == 0) File.Delete(file); else File.WriteAllBytes(file, new byte[length]);
        Assert.Throws<InvalidDataException>(() => f.Import()); Assert.False(Directory.Exists(f.Output));
    }

    private static PortalSnapshot Portal() => new() { PortalId = 5, OwnerEntityId = 1, SourceLevelId = 1, DestinationLevelId = 0, Bidirectional = true, RemainingTicks = 100 };
}
