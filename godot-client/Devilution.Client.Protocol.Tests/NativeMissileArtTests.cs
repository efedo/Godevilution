using System.Text.Json;
using Google.Protobuf;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Devilution.Tools.NativeMissileArt;
using Devilution.Tools.NativeMonsterArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMissileArtTests
{
    internal static void ImportsEveryNamedBaseGraphicEveryDirectionAndPhaseWithItsNativeBoundsAndOpaqueCompositing()
    {
        var floors = Enumerable.Range(0, 17).Select(level => new NativeMonsterProfileBinding(
            ItemArtFixture.Hash, (uint)level, Devilution.Domain.NativeDungeonFamilies.Location((uint)level))).ToArray();
        using var f = new MissileArtFixture();
        var data = f.Import(new NativeMonsterProfileSelection(floors, [], []));
        var catalog = NativeItemArtTests.Parse(data);
        Assert.Equal(200, data.Clips.Count);
        Assert.True(File.Exists(Path.Combine(f.Output, ".gdignore")));
        foreach (var d in NativeMissileGraphics.All.Where(d => d.Name.Length != 0))
            foreach (var floor in floors) {
                Assert.True(catalog.TryGetClip("missile", d.Id, floor.ContentManifestHash, floor.LevelId, out var clip),
                    $"Missing {d.Symbol} on L{floor.LevelId}.");
                Assert.Equal(d.Groups, clip.Delays.Length); Assert.Equal("opaque", clip.Blend);
                Assert.Equal(d.Lengths.Take(d.Groups).Sum(), clip.Frames.Count);
                foreach (var region in clip.Frames) {
                    Assert.Equal((-32 - d.Width2, 0), (region.AnchorX, region.AnchorY));
                    Assert.Equal(d.Width, region.Width);
                }
                for (var direction = 0; direction < d.Groups; direction++)
                    for (var frame = 0; frame < d.Lengths[direction]; frame++) {
                        var state = new ProjectileSnapshot { LevelId = floor.LevelId, RemainingTicks = 99, NativeAnimation = new() {
                            Graphic = (uint)d.Id, Direction = (uint)direction, Frame = (uint)frame, FrameCount = (uint)d.Lengths[direction],
                            TicksPerFrame = (uint)(d.Animated ? Math.Max(1, d.Delays[direction]) : 0), Loop = true,
                        } };
                        Assert.True(NativeMissilePresentation.TryResolve(catalog, state, floor.ContentManifestHash,
                            floor.LevelId, 100, 100, out var selected), $"{d.Symbol} on L{floor.LevelId}, direction {direction}, frame {frame}.");
                        Assert.Equal((direction, frame), (selected.Region.Direction, selected.Region.Frame));
                    }
            }
        foreach (var atlas in data.Atlases) Assert.True(NativeSpriteCatalog.ValidatePng(File.ReadAllBytes(Path.Combine(f.Output, atlas.Path)), atlas));
    }
    [Fact]
    public void StoneCorpseUsesTheTerminalShatterFrameOnlyAfterTheProjectileIsGone()
    {
        using var fixture = new MissileArtFixture();
        var catalog = NativeItemArtTests.Parse(fixture.Import());
        var target = new MonsterSnapshot { EntityId = 91, NativeMonsterType = 17, Petrified = true };
        Assert.True(NativeMonsterPresentation.IsStoneCorpse(target));
        var shatter = new ProjectileSnapshot {
            TargetEntityId = 91, RemainingTicks = 1,
            NativeAnimation = new() { Graphic = 18, Frame = 10, FrameCount = 12 },
        };
        Assert.True(NativeMonsterPresentation.HasStoneShatter(91, [shatter]));
        Assert.False(NativeMonsterPresentation.HasStoneShatter(91, []));
        Assert.False(NativeMonsterPresentation.HasStoneShatter(92, [shatter]));
        foreach (var level in new uint[] { 1, 5 }) {
            Assert.True(NativeMissilePresentation.TryResolveStoneCorpse(catalog, ItemArtFixture.Hash, level, out var corpse));
            Assert.Equal((18, 0, 11, -64), (corpse.Clip.Id, corpse.Region.Direction, corpse.Region.Frame, corpse.Region.AnchorX));
        }
        Assert.False(NativeMissilePresentation.TryResolveStoneCorpse(catalog, new string('b', 64), 1, out _));
        target.Alive = true;
        Assert.False(NativeMonsterPresentation.IsStoneCorpse(target));
    }

    [Fact]
    public void NativeHiddenFlagBeatsNativeMissileFallbackIdentity()
    {
        var projectile = new ProjectileSnapshot { NativeVisual = NativeProjectileVisual.MonsterLightning,
            NativeMissileId = "Lightning", PresentationKind = Devilution.Protocol.V1.ProjectilePresentationKind.Hidden };
        Assert.Equal(Devilution.Client.Protocol.ProjectilePresentationKind.Hidden, ProjectilePresentationStyle.Resolve(projectile));
        projectile.PresentationKind = Devilution.Protocol.V1.ProjectilePresentationKind.Unspecified;
        Assert.Equal(Devilution.Client.Protocol.ProjectilePresentationKind.MonsterLightning, ProjectilePresentationStyle.Resolve(projectile));
    }

    [Fact]
    public void UniqueSourceTrnUsesNativeTranslationPixelsAndSurvivesSourceDeathAtTheLookupBoundary()
    {
        using var f = new MissileArtFixture(); var trn = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(); trn[1] = 42;
        f.Write("monsters/monsters/unique.trn", trn);
        var data = f.Import([new(0, "cathedral", "monsters/monsters/unique.trn")]); var catalog = NativeItemArtTests.Parse(data);
        Assert.True(catalog.TryGetClip("missile-unique", 64, ItemArtFixture.Hash, 1, out var unique));
        var r = unique.Frames[0]; var atlas = data.Atlases.Single(a => a.Id == r.AtlasId);
        var rgba = NativeMonsterArtFixture.Png(File.ReadAllBytes(Path.Combine(f.Output, atlas.Path)));
        Assert.Equal(42, rgba.Rgba[(r.Y * rgba.Width + r.X) * 4]);
        var p = new ProjectileSnapshot { RemainingTicks = 99, NativeAnimation = new() { Graphic = 0, FrameCount = 16 } };
        Assert.True(NativeMissilePresentation.TryResolve(catalog, p, ItemArtFixture.Hash, 1, 0, 0, out var selected, nativeUniqueType: 0));
        Assert.Equal("missile-unique", selected.Clip.Kind); Assert.False(NativeMissilePresentation.TryResolve(catalog, p, ItemArtFixture.Hash, 1, 0, 0, out _, nativeUniqueType: 1));
    }
    [Fact]
    public void ProcedurallySpawnedMissilesUseTheirUniqueSourcesTranslatedArt()
    {
        using var f = new MissileArtFixture();
        var trn = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        trn[1] = 42;
        f.Write("monsters/monsters/bfds.trn", trn);
        f.Write("monsters/monsters/general.trn", trn);
        var cases = new (int Unique, int Type, uint Level, NativeMissileGraphic Graphic, NativeProjectileVisual Visual)[] {
            (42, 46, 6, NativeMissileGraphic.AcidPuddle, NativeProjectileVisual.AcidPuddle), // Deathspit
            (55, 47, 8, NativeMissileGraphic.AcidPuddle, NativeProjectileVisual.AcidPuddle), // Chaoshowler
            (66, 47, 10, NativeMissileGraphic.AcidPuddle, NativeProjectileVisual.AcidPuddle), // Plaguewrath
            (80, 87, 12, NativeMissileGraphic.Inferno, NativeProjectileVisual.Inferno), // Windspawn's base type
            (89, 106, 14, NativeMissileGraphic.FlashBottom, NativeProjectileVisual.FlashBottom), // Dreadjudge
            (89, 106, 14, NativeMissileGraphic.FlashTop, NativeProjectileVisual.FlashTop),
            (93, 107, 15, NativeMissileGraphic.FlashBottom, NativeProjectileVisual.FlashBottom), // The Vizier
            (93, 107, 15, NativeMissileGraphic.FlashTop, NativeProjectileVisual.FlashTop),
        };
        var selection = new NativeMonsterProfileSelection(
            Enumerable.Range(1, 16).Select(level => new NativeMonsterProfileBinding(
                ItemArtFixture.Hash, (uint)level, Devilution.Domain.NativeDungeonFamilies.Location((uint)level))).ToArray(),
            [],
            cases.Select(c => new NativeMonsterUniqueBinding(c.Unique, c.Type,
                Devilution.Domain.NativeDungeonFamilies.Location(c.Level))).Distinct().ToArray());
        var data = f.Import(selection);
        var catalog = NativeItemArtTests.Parse(data);

        foreach (var (unique, _, level, graphic, visual) in cases) {
            Assert.True(NativeMissileGraphics.TryGet((int)graphic, out var definition));
            for (var direction = 0; direction < definition.Groups; direction++) {
                var projectile = new ProjectileSnapshot {
                    LevelId = level, RemainingTicks = 1, Phase = direction == 1 ? 1 : 0, NativeVisual = visual,
                };
                Assert.True(NativeMissilePresentation.TryResolve(catalog, projectile, ItemArtFixture.Hash, level, 100, 100,
                    out var restored, (uint)unique), $"Missing unique {unique} art for {graphic} on L{level}.");
                projectile.NativeAnimation = new() {
                    Graphic = (uint)graphic, Direction = (uint)direction, FrameCount = (uint)definition.Lengths[direction],
                };
                Assert.True(NativeMissilePresentation.TryResolve(catalog, projectile, ItemArtFixture.Hash, level, 100, 100,
                    out var live, (uint)unique));
                Assert.Equal(restored, live);
                Assert.Equal("missile-unique", live.Clip.Kind);
                Assert.Equal((unique + 1) * 64 + (int)graphic, live.Clip.Id);
                Assert.Equal(direction, live.Region.Direction);
                var atlas = data.Atlases.Single(a => a.Id == live.Region.AtlasId);
                var (width, _, rgba) = NativeMonsterArtFixture.Png(File.ReadAllBytes(Path.Combine(f.Output, atlas.Path)));
                Assert.Equal(42, rgba[(live.Region.Y * width + live.Region.X) * 4]);
            }
        }
    }

    [Theory]
    [InlineData(0)] [InlineData(255)]
    public void RequiredUniqueTranslationsMustExistAndContainExactly256Bytes(int size)
    {
        using var f = new MissileArtFixture(); if (size != 0) f.Write("monsters/monsters/unique.trn", new byte[size]);
        Assert.Throws<InvalidDataException>(() => f.Import([new(0, "cathedral", "monsters/monsters/unique.trn")]));
        Assert.False(Directory.Exists(f.Output));
    }
    [Fact]
    public void ClientModelAdmitsThePublishedCursorAndRejectsInvalidReplacementWithoutMutatingTheAdmittedFrame()
    {
        var snapshot = new Snapshot { Tick = 10, Players = { new PlayerSnapshot { EntityId = 7, LevelId = 1 } },
            Projectiles = { new ProjectileSnapshot { EntityId = 100, SourceEntityId = 7, SpellId = 3, LevelId = 1, RemainingTicks = 99,
                Behavior = 4, NativeVisual = NativeProjectileVisual.ThinLightning, NativeAnimation = new() { Graphic = 21, FrameCount = 8, TicksPerFrame = 1, Loop = true } } } };
        snapshot = Snapshot.Parser.ParseFrom(snapshot.ToByteArray());
        var model = new AuthoritativeClientModel(); model.Apply(new AuthoritativeClientMessage(Snapshot: snapshot));
        Assert.Equal(0U, model.Snapshot!.Projectiles[0].NativeAnimation.Frame);
        var lit = snapshot.Clone(); lit.Tick++; lit.Projectiles[0].NativeAnimation.LightRadius = 4;
        lit.Projectiles[0].NativeAnimation.LightOffsetX = 3; lit.Projectiles[0].NativeAnimation.LightOffsetY = -4;
        model.Apply(new AuthoritativeClientMessage(Snapshot: lit));
        Assert.Equal(4U, model.Snapshot.Projectiles[0].NativeAnimation.LightRadius);
        Assert.Equal((3, -4), (model.Snapshot.Projectiles[0].NativeAnimation.LightOffsetX, model.Snapshot.Projectiles[0].NativeAnimation.LightOffsetY));
        var excessiveLight = lit.Clone(); excessiveLight.Tick++; excessiveLight.Projectiles[0].NativeAnimation.LightRadius = 16;
        Assert.Throws<InvalidDataException>(() => model.Apply(new AuthoritativeClientMessage(Snapshot: excessiveLight)));
        Assert.Equal(4U, model.Snapshot.Projectiles[0].NativeAnimation.LightRadius);
        foreach (var (x, y) in new[] { (-129, 0), (128, 0), (0, -129), (0, 128) }) {
            var badOffset = lit.Clone(); badOffset.Tick++;
            badOffset.Projectiles[0].NativeAnimation.LightOffsetX = x; badOffset.Projectiles[0].NativeAnimation.LightOffsetY = y;
            Assert.Throws<InvalidDataException>(() => model.Apply(new AuthoritativeClientMessage(Snapshot: badOffset)));
            Assert.Equal((3, -4), (model.Snapshot.Projectiles[0].NativeAnimation.LightOffsetX, model.Snapshot.Projectiles[0].NativeAnimation.LightOffsetY));
        }
        var invalid = snapshot.Clone(); invalid.Tick += 2; invalid.Projectiles[0].NativeAnimation.Frame = 8;
        Assert.Throws<InvalidDataException>(() => model.Apply(new AuthoritativeClientMessage(Snapshot: invalid)));
        Assert.Equal(0U, model.Snapshot.Projectiles[0].NativeAnimation.Frame);
    }
    [Theory]
    [InlineData("missiles/arrows.cl2")] [InlineData("missiles/fireba16.cl2")] [InlineData("missiles/acidbf8.cl2")]
    [InlineData("missiles/guard3.cl2")] [InlineData("missiles/sklball9.cl2")]
    [InlineData("missiles/magblos.cl2")] [InlineData("levels/l2data/l2_1.pal")]
    public void RequiredMissileSourcesCannotPublishAnIncompleteReusablePack(string path)
    {
        using var f = new MissileArtFixture(); File.Delete(Path.Combine(f.Root, path));
        var ex = Assert.Throws<InvalidDataException>(() => f.Import()); Assert.Contains(path, ex.Message);
        Assert.False(Directory.Exists(f.Output)); Assert.Empty(Directory.EnumerateDirectories(f.Root, ".*.staging-*"));
    }
    [Fact]
    public void MalformedCl2AndChangedTimingMetadataAbortPublication()
    {
        using var f = new MissileArtFixture(); File.WriteAllBytes(Path.Combine(f.Root, "missiles/arrows.cl2"), [1, 2, 3]);
        Assert.Throws<InvalidDataException>(() => f.Import()); Assert.False(Directory.Exists(f.Output));
        var table = Path.Combine(f.Metadata, "missiles/missile_sprites.tsv");
        File.WriteAllText(table, File.ReadAllText(table).Replace("Arrow\t96\t16", "Arrow\t97\t16", StringComparison.Ordinal));
        Assert.Contains("Arrow", Assert.Throws<InvalidDataException>(() => f.Import()).Message);
    }
    [Theory]
    [InlineData(1, 1, 0, 0)] [InlineData(0, 1, 2, 1)] [InlineData(-1, 1, 4, 2)] [InlineData(-1, 0, 6, 3)]
    [InlineData(-1, -1, 8, 4)] [InlineData(0, -1, 10, 5)] [InlineData(1, -1, 12, 6)] [InlineData(1, 0, 14, 7)]
    [InlineData(1, 3, 1, 1)] [InlineData(3, 1, 15, 7)]
    public void DirectionSelectionUsesNativeIntegerThresholds(int x, int y, int sixteen, int eight)
    {
        Assert.Equal(sixteen, NativeMissileGraphics.Direction16(40, 40, 40 + x, 40 + y));
        Assert.Equal(eight, NativeMissileGraphics.Direction8(40, 40, 40 + x, 40 + y));
        Assert.Equal(sixteen, Devilution.Diablo.NativeMissileGraphics.Direction16(40, 40, 40 + x, 40 + y));
    }
    [Fact]
    public void HeldReverseLoopingAndTerminalCursorsHonorNativeFrameTickAndNeverRestartOnAdmission()
    {
        var a = new ProjectileAnimationSnapshot { Graphic = 3, Frame = 2, FrameTick = 1, TicksPerFrame = 2, FrameCount = 8, Loop = true };
        Assert.Equal(4, NativeMissilePresentation.Frame(a, 100, 103.25));
        var fresh = a.Clone(); fresh.Frame = 3;
        Assert.Equal(4, NativeMissilePresentation.Frame(fresh, 102, 103.25));
        a.TicksPerFrame = 0; a.FrameTick = 0; Assert.Equal(2, NativeMissilePresentation.Frame(a, 100, 999));
        a.TicksPerFrame = 1; a.Reverse = true; Assert.Equal(7, NativeMissilePresentation.Frame(a, 100, 103));
        a.Loop = false; Assert.Equal(0, NativeMissilePresentation.Frame(a, 100, 999));
        a.Reverse = false; Assert.Equal(7, NativeMissilePresentation.Frame(a, 100, 999));
        Assert.Equal(2, NativeMissilePresentation.Frame(a, 100, double.NaN));
        Assert.Equal(2, NativeMissilePresentation.Frame(a, 100, 999, remainingTicks: 1));
    }
    [Theory]
    [InlineData("graphic")] [InlineData("direction")] [InlineData("frame")] [InlineData("frame-tick")]
    [InlineData("frame-count")] [InlineData("held-tick")]
    public void InvalidCursorsAreRejectedBeforeTheyCanReachTheRenderer(string defect)
    {
        var a = new ProjectileAnimationSnapshot { Graphic = 3, FrameCount = 8, TicksPerFrame = 1 };
        Assert.True(NativeProjectileAnimationValidation.IsValid(a));
        switch (defect) {
        case "graphic": a.Graphic = 59; break;
        case "direction": a.Direction = 16; break;
        case "frame": a.Frame = 8; break;
        case "frame-tick": a.FrameTick = 1; break;
        case "frame-count": a.FrameCount = 9; break;
        case "held-tick": a.TicksPerFrame = 0; a.FrameTick = 1; break;
        }
        Assert.False(NativeProjectileAnimationValidation.IsValid(a)); Assert.True(NativeProjectileAnimationValidation.IsValid(null));
    }
    [Fact]
    public void PlacementUsesNativeFixedPointTravelAndPredrawMatchesFlashTopAndAcidPuddle()
    {
        var p = new ProjectileSnapshot { NativeMissileId = "Firebolt", PositionX = 11, PositionY = 10, StartX = 10, StartY = 10,
            TraveledX = 32 << 16, TraveledY = 16 << 16, VelocityX = 16 << 16, RemainingTicks = 10 };
        Assert.Equal(new ClientPresentationPosition(11, 10), NativeMissilePresentation.Position(p, 100, 100));
        Assert.Equal(new ClientPresentationPosition(11.25, 9.75), NativeMissilePresentation.Position(p, 100, 101));
        p.Phase = 1; Assert.Equal(new ClientPresentationPosition(11, 10), NativeMissilePresentation.Position(p, 100, 101));
        p.TraveledX = 40 << 16; p.VelocityX = 0;
        Assert.Equal(new ClientPresentationPosition(11.125, 9.875), NativeMissilePresentation.Position(p, 100, 109)); // Impact keeps the fractional endpoint.
        p.NativeAnimation = new() { Graphic = (uint)NativeMissileGraphic.AcidPuddle }; Assert.True(NativeMissilePresentation.PreDraw(p));
        p.NativeAnimation.Graphic = (uint)NativeMissileGraphic.FlashTop; Assert.True(NativeMissilePresentation.PreDraw(p));
        p.NativeAnimation.Graphic = (uint)NativeMissileGraphic.Fireball; Assert.False(NativeMissilePresentation.PreDraw(p));
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void NativeSpritePlacementSharesCollisionClampingWithLightingAndNeverExtrapolatesPastOneTick(bool wall)
    {
        var p = new ProjectileSnapshot { EntityId = 9, NativeMissileId = "Firebolt", LevelId = 1,
            StartX = 10, StartY = 10, PositionX = 10, PositionY = 10, VelocityX = 64 << 16, VelocityY = 64 << 16, RemainingTicks = 999 };
        var scene = new Snapshot { LevelGeometry = { new LevelGeometrySnapshot { LevelId = 1, Width = 32, Height = 32 } } };
        if (wall) scene.LevelGeometry[0].MissileBlockedCells.Add(11 * 32 + 13);
        var point = NativeMissilePresentation.Position(p, 100, 999, scene);
        Assert.Equal(AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 100, 999, scene), point);
        Assert.Equal(wall ? (10, 10) : (13, 11), NativeMissilePresentation.RenderCell(p, point));
        Assert.Equal(wall ? new ClientPresentationPosition(10.46875, 10.15625) : new ClientPresentationPosition(13, 11), point);
        Assert.Equal(point, NativeMissilePresentation.Position(p, 100, 101, scene));
        p.Phase = 1; p.TraveledX = 40 << 16; p.TraveledY = 16 << 16;
        Assert.Equal(new ClientPresentationPosition(11.125, 9.875), NativeMissilePresentation.Position(p, 100, 999, scene));
    }
    [Theory]
    [InlineData(-0.5, -0.5, 9, 9)] [InlineData(0.5, 0.5, 11, 11)]
    [InlineData(-0.25, 0.75, 10, 11)]
    public void PresentedTileRoundsNativeDisplacementRatherThanAbsoluteCoordinates(double x, double y, int cellX, int cellY)
    {
        var p = new ProjectileSnapshot { NativeMissileId = "Arrow", StartX = 10, StartY = 10,
            PositionX = 10, PositionY = 10, VelocityX = 1 << 16 };
        Assert.Equal((cellX, cellY), NativeMissilePresentation.RenderCell(p, new(10 + x, 10 + y)));
    }
    [Fact]
    public void MissingPackUnknownGraphicWrongProfileAndInventedAdditiveBlendUseExplicitFallback()
    {
        var data = MissileArtFixture.PresentationData(); var catalog = NativeItemArtTests.Parse(data);
        var p = new ProjectileSnapshot { RemainingTicks = 99, NativeAnimation = new() { Graphic = 3, FrameCount = 8, TicksPerFrame = 1 } };
        Assert.True(NativeMissilePresentation.TryResolve(catalog, p, ItemArtFixture.Hash, 1, 0, 0, out _));
        Assert.False(NativeMissilePresentation.TryResolve(null, p, ItemArtFixture.Hash, 1, 0, 0, out _));
        Assert.False(NativeMissilePresentation.TryResolve(catalog, p, new string('b', 64), 1, 0, 0, out _));
        var bad = data with { Clips = [data.Clips[0] with { Blend = "additive" }] };
        Assert.False(NativeMissilePresentation.TryResolve(NativeItemArtTests.Parse(bad), p, ItemArtFixture.Hash, 1, 0, 0, out _));
        p.NativeAnimation.Graphic = 27;
        Assert.False(NativeMissilePresentation.TryResolve(catalog, p, ItemArtFixture.Hash, 1, 0, 0, out _));
        p.NativeAnimation = null; p.NativeVisual = NativeProjectileVisual.Lightning; // Old peers still get native art from visual identity.
        Assert.True(NativeMissilePresentation.TryResolve(catalog, p, ItemArtFixture.Hash, 1, 0, 0, out _));
    }
    [Fact]
    public void ThirtyNativeMissileSelectionsAllocateNothingPerFrame()
    {
        var catalog = NativeItemArtTests.Parse(MissileArtFixture.PresentationData());
        var p = new ProjectileSnapshot { RemainingTicks = 99, NativeAnimation = new() { Graphic = 3, FrameCount = 8, TicksPerFrame = 1, Loop = true } };
        void Draw() { for (var i = 0; i < 30000; i++) NativeMissilePresentation.TryResolve(catalog, p, ItemArtFixture.Hash, 1, 10, 11.5, out _); }
        Draw(); var before = GC.GetAllocatedBytesForCurrentThread(); Draw(); Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 256);
    }
}

internal sealed class MissileArtFixture : IDisposable
{
    internal string Root { get; } = Directory.CreateTempSubdirectory("native-missile-art-").FullName;
    internal string Output => Path.Combine(Root, "output");
    internal string Metadata => Path.Combine(Root, "metadata");
    private string RepositoryRoot { get; }
    internal MissileArtFixture()
    {
        var repo = new DirectoryInfo(AppContext.BaseDirectory); while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "AGENTS.md"))) repo = repo.Parent;
        var table = Path.Combine(Metadata, "missiles/missile_sprites.tsv"); Directory.CreateDirectory(Path.GetDirectoryName(table)!);
        RepositoryRoot = repo!.FullName;
        File.Copy(Path.Combine(RepositoryRoot, "assets/txtdata/missiles/missile_sprites.tsv"), table);
        Write("plrgfx/infra.trn", Enumerable.Range(0, 256).Select(i => (byte)i).ToArray());
        foreach (var d in NativeMissileGraphics.All.Where(d => d.Name.Length != 0))
            for (var direction = 0; direction < d.Groups; direction++)
                Write($"missiles/{d.Name}{(d.Groups == 1 ? "" : (direction + 1).ToString())}.cl2", List(d.Width, d.Lengths[direction]));
        foreach (var path in new[] { "levels/towndata/town.pal", "levels/l1data/l1_1.pal", "levels/l2data/l2_1.pal",
                     "levels/l3data/l3_1.pal", "levels/l4data/l4_1.pal" }) {
            var palette = new byte[768]; for (var i = 0; i < 256; i++) palette[i * 3] = (byte)i; Write(path, palette);
        }
    }
    internal NativeSpriteCatalogData Import(IReadOnlyList<NativeMissileUniqueTranslation>? uniques = null)
    {
        NativeMissileArtCompiler.Import(new(Root, Metadata, [], Output), ItemArtFixture.Bindings, uniques);
        return ReadCatalog();
    }
    internal NativeSpriteCatalogData Import(NativeMonsterProfileSelection selection)
    {
        NativeMissileArtCompiler.Import(new(Root, Path.Combine(RepositoryRoot, "assets/txtdata"), [], Output), selection);
        return ReadCatalog();
    }
    private NativeSpriteCatalogData ReadCatalog()
        => JsonSerializer.Deserialize<NativeSpriteCatalogData>(File.ReadAllText(Path.Combine(Output, NativeMissileArtCompiler.CatalogFileName)), NativeSpriteCatalogFormat.Json)!;
    internal void Write(string path, byte[] bytes) { var file = Path.Combine(Root, path); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllBytes(file, bytes); }
    internal static byte[] List(int width, int count)
    {
        var frames = new List<byte[]>();
        for (var i = 0; i < count; i++) {
            using var f = new MemoryStream(); using var w = new BinaryWriter(f); w.Write((ushort)10); w.Write(new byte[8]);
            for (var x = 0; x < width;) { var run = Math.Min(63, width - x); w.Write((byte)(256 - run)); for (var n = 0; n < run; n++) w.Write((byte)(i + 1)); x += run; }
            frames.Add(f.ToArray());
        }
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream); writer.Write((uint)count); var offset = (count + 2) * 4;
        foreach (var frame in frames) { writer.Write((uint)offset); offset += frame.Length; } writer.Write((uint)offset); foreach (var frame in frames) writer.Write(frame);
        return stream.ToArray();
    }
    internal static NativeSpriteCatalogData PresentationData() => new(1, "", "missiles", [new(ItemArtFixture.Hash, 1, "cathedral")], [],
        [new(0, "sprites/0.png", 768, 1, new string('f', 64))],
        [new("missile", 3, "cathedral", [1], "opaque", Enumerable.Range(0, 8).Select(i => new NativeSpriteFrame(0, i, 0, i * 96, 0, 96, 1, -48, 0)).ToArray())], []);
    public void Dispose() => Directory.Delete(Root, true);
}
