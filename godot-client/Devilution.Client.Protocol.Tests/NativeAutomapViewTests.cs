using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeAutomapViewTests
{
    [Fact]
    public void MapUsesOneBasedAmpRecordsAndNativeFamilyCorrections()
    {
        var amp = new byte[192 * 2];
        amp[0] = (byte)NativeMapType.Diamond;
        amp[1] = (byte)NativeMapFlags.Stairs;
        var caves = NativeAutomapTables.DecodeAmp(amp, 3);
        Assert.Equal(default, NativeAutomapTables.Tile(caves, 0));
        Assert.Equal(new NativeMapTile(NativeMapType.Diamond, NativeMapFlags.Stairs), NativeAutomapTables.Tile(caves, 1));
        Assert.Equal(new NativeMapTile(NativeMapType.CaveVerticalWood, NativeMapFlags.HorizontalDoor),
            NativeAutomapTables.Tile(caves, 147));
        Assert.Equal(NativeMapType.Lava, NativeAutomapTables.Tile(caves, 33).Type);
        Assert.Equal(NativeMapType.FenceHorizontal, NativeAutomapTables.Tile(NativeAutomapTables.DecodeAmp(amp, 2), 42).Type);
        Assert.Equal(NativeMapType.PentagramOpen, NativeAutomapTables.Tile(NativeAutomapTables.DecodeAmp(amp, 4), 112).Type);
        Assert.Throws<InvalidDataException>(() => NativeAutomapTables.DecodeAmp([1, 0], 3));
        amp[0] = 60;
        Assert.Throws<InvalidDataException>(() => NativeAutomapTables.DecodeAmp(amp, 1));
    }

    [Fact]
    public void TownUsesTheBundledDunAndStartsWithItsStreetMapKnown()
    {
        var dun = new byte[4 + NativeAutomapTables.CellCount * 2];
        dun[0] = dun[2] = 40;
        dun[4 + 2 * (1 + 2 * 40)] = 1;
        var table = Tables(0) with { TownTiles = NativeAutomapTables.DecodeTownLayout(dun) };
        var town = Player(0, 10, 12);
        var view = new NativeAutomapView();
        Assert.True(view.Observe(new LevelGeometrySnapshot { Width = 112, Height = 112 }, table, town, [town]));
        Assert.Equal(NativeMapType.Diamond, view.VisibleTile(1, 2).Type);
        Assert.Equal(NativeMapDiscovery.Self, view.Discovery(39, 39));
        Assert.Equal(new MapPoint(1, 2), NativeAutomapView.WorldCell(10, 12, town: true));
    }

    [Fact]
    public void GeneratedCathedralOpensWithItsSeparateAutomapLayerAfterTown()
    {
        var view = new NativeAutomapView();
        var town = Player(0, 16, 16);
        Assert.True(view.Observe(new LevelGeometrySnapshot { Width = 112, Height = 112 },
            Tables(0) with { TownTiles = new byte[1600] }, town, [town]));
        var level = Geometry(1);
        level.NativeMegaTileLayer.Clear();
        level.NativeAutomapTiles.Add(Enumerable.Repeat(1U, 1600));
        var hero = Player(1, 24, 24);
        Assert.True(view.Observe(level, Tables(1), hero, [hero]));
        view.Toggle();
        Assert.True(view.HasMap && view.Open);
        Assert.Equal(NativeMapType.Diamond, view.VisibleTile(4, 4).Type);
    }

    [Fact]
    public void SetLevelReadsItsOwnAutomapWithTheCorrectRenderFamily()
    {
        const uint chamber = 0x8000_0005;
        var geometry = new LevelGeometrySnapshot {
            LevelId = chamber, Width = 112, Height = 112,
            NativeSetLevel = new NativeSetLevelView { RenderDepth = 5, PaletteVariant = 2 },
        };
        geometry.NativePieceLayer.Add(Enumerable.Repeat(1U, 112 * 112));
        geometry.NativeSetLevel.AutomapTiles.Add(Enumerable.Repeat(1U, 40 * 40));
        Assert.True(Devilution.Protocol.NativeSetLevelPresentation.IsValid(geometry));
        var hero = Player(chamber, 24, 24);
        var view = new NativeAutomapView();
        Assert.True(view.Observe(geometry, Tables(2), hero, [hero]));
        Assert.Equal(chamber, view.Level);
        Assert.Equal(NativeMapType.Diamond, view.VisibleTile(4, 4).Type);

        geometry.NativeSetLevel.RenderDepth = 9;
        Assert.False(Devilution.Protocol.NativeSetLevelPresentation.IsValid(geometry));
    }

    [Fact]
    public void DiscoveryFollowsNativeVisionAndRetainsWhatWasSeenOnRevisit()
    {
        var geometry = Geometry(1);
        for (var y = 15; y < 29; y++) geometry.NativeVisionBlockedCells.Add(y * 112 + 21);
        var self = Player(1, 20, 20);
        self.LightRadius = 5;
        var view = new NativeAutomapView();
        var table = Tables(1);
        view.Observe(geometry, table, self, [self]);
        Assert.Equal(NativeMapDiscovery.Self, view.Discovery(2, 2));
        Assert.Equal(NativeMapDiscovery.None, view.Discovery(3, 2));

        var opened = geometry.Clone();
        opened.NativeVisionBlockedCells.Clear();
        Assert.True(view.Observe(opened, table, self, [self]));
        Assert.Equal(NativeMapDiscovery.Self, view.Discovery(3, 2));
        Assert.False(view.Observe(opened, table, self, [self]));

        var other = Player(2, 76, 76);
        view.Observe(Geometry(2), Tables(1), other, [other]);
        Assert.Equal(NativeMapDiscovery.None, view.Discovery(3, 2));
        view.Observe(opened, table, self, [self]);
        Assert.Equal(NativeMapDiscovery.Self, view.Discovery(3, 2));
        view.Reset();
        Assert.False(view.HasMap);
    }

    [Fact]
    public void ColdResumeRestoresOrdinaryDiscoveryPerFloorAndOnlyForTheResumedViewer()
    {
        var directory = Directory.CreateTempSubdirectory("native-automap-").FullName;
        try {
            var bookmark = Path.Combine(directory, "session", "resume-token.txt");
            string FileFor(uint viewer, string runtime) => NativeAutomapSave.PathForViewer(bookmark,
                Path.Combine(directory, runtime, "automap"), "resume-token", viewer);
            var tables = Tables(1);
            var view = new NativeAutomapView();
            view.Restore(FileFor(1, "first-run"));
            view.Observe(Geometry(1), tables, Player(1, 20, 20), [Player(1, 20, 20)]);
            view.Observe(Geometry(2), tables, Player(2, 30, 30), [Player(2, 30, 30)]);
            view.Save();

            var resumed = new NativeAutomapView();
            resumed.Restore(FileFor(1, "second-run"));
            resumed.Observe(Geometry(2), tables, Player(2, 76, 76), [Player(2, 76, 76)]);
            Assert.Equal(NativeMapDiscovery.Self, resumed.Discovery(7, 7));
            Assert.Equal(NativeMapDiscovery.None, resumed.Discovery(2, 2));
            resumed.Observe(Geometry(1), tables, Player(1, 76, 76), [Player(1, 76, 76)]);
            Assert.Equal(NativeMapDiscovery.Self, resumed.Discovery(2, 2));

            resumed.Restore(FileFor(2, "second-run")); // Other viewer or an older save with no discovery file.
            resumed.Observe(Geometry(1), tables, Player(1, 76, 76), [Player(1, 76, 76)]);
            Assert.Equal(NativeMapDiscovery.None, resumed.Discovery(2, 2));
            Assert.Equal(NativeMapDiscovery.Self, resumed.Discovery(30, 30));
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ShrineAndPartyDiscoveryStayDistinctFromLocalVision()
    {
        var view = new NativeAutomapView();
        var local = Player(1, 20, 20);
        var remote = Player(1, 50, 50);
        remote.EntityId = 2;
        remote.HostileMode = true;
        var table = Tables(1);
        var geometry = Geometry(1);
        view.Observe(geometry, table, local, [local, remote]);
        Assert.Equal(NativeMapDiscovery.None, view.Discovery(17, 17));

        local.FullyExploredLevelIds.Add(1);
        view.Observe(geometry, table, local, [local, remote]);
        Assert.Equal(NativeMapDiscovery.Self, view.Discovery(2, 2));
        Assert.Equal(NativeMapDiscovery.Shrine, view.Discovery(17, 17));

        remote.HostileMode = false;
        view.Observe(geometry, table, local, [local, remote]);
        Assert.Equal(NativeMapDiscovery.Party, view.Discovery(17, 17));
    }

    [Fact]
    public void CornerArchAndStairsUseNativeTileFlagsAndProjection()
    {
        var geometry = Geometry(1);
        var tables = Tables(1);
        Set(2, NativeMapType.Corner, 0);
        Set(3, NativeMapType.Horizontal, NativeMapFlags.HorizontalArch);
        Set(4, NativeMapType.Vertical, NativeMapFlags.VerticalArch);
        Set(5, NativeMapType.None, NativeMapFlags.Stairs);
        geometry.NativeMegaTileLayer[2 + 2 * 40] = 2;
        geometry.NativeMegaTileLayer[1 + 2 * 40] = 3;
        geometry.NativeMegaTileLayer[2 + 1 * 40] = 4;
        geometry.NativeMegaTileLayer[3 + 3 * 40] = 5;
        var self = Player(1, 20, 20);
        self.FullyExploredLevelIds.Add(1);
        var view = new NativeAutomapView();
        view.Observe(geometry, tables, self, [self]);

        Assert.Equal(NativeMapType.Diamond, view.Tile(2, 2).Type);
        var strokes = new List<NativeMapStroke>();
        new NativeAutomapPainter(strokes, 1, scale: 50).DrawTile(view, new(0, 0), new(3, 3));
        Assert.Equal(4, strokes.Count);
        Assert.Equal(new NativeMapStroke(new(-4, -2), new(12, 6), 243), strokes[0]);
        Assert.Equal(new MapPoint(16, 8), NativeAutomapView.Project(1, 0, 50));
        Assert.Equal(new MapPoint(-16, 8), NativeAutomapView.Project(0, 1, 50));

        void Set(int id, NativeMapType type, NativeMapFlags flags)
        {
            tables.Definitions[id * 2] = (byte)type;
            tables.Definitions[id * 2 + 1] = (byte)flags;
        }
    }

    [Fact]
    public void PanClampsToCoarseMapAndZoomResetsAtANewSession()
    {
        var view = new NativeAutomapView();
        view.Toggle();
        view.Move(new(-40, -40), 20, 20);
        Assert.Equal(new MapPoint(-2, -2), view.Pan);
        view.Zoom(-1);
        view.Zoom(-1);
        Assert.Equal(25, view.Scale);
        for (var i = 0; i < 12; i++) view.Zoom(1);
        Assert.Equal(200, view.Scale);
        view.Toggle();
        view.Toggle();
        Assert.Equal(default, view.Pan);
        Assert.Equal(200, view.Scale);
        view.Reset();
        Assert.False(view.Open);
        Assert.Equal(50, view.Scale);
    }

    private static NativeUiAutomapData Tables(int family)
    {
        var definitions = new byte[512];
        definitions[2] = (byte)NativeMapType.Diamond;
        return new(family, NativeAutomapTables.AmpPath(family), definitions);
    }

    private static LevelGeometrySnapshot Geometry(uint level)
    {
        var geometry = new LevelGeometrySnapshot { LevelId = level, Width = 112, Height = 112 };
        geometry.NativeMegaTileLayer.Add(Enumerable.Repeat(1U, 1600));
        return geometry;
    }

    private static PlayerSnapshot Player(uint level, int x, int y)
        => new() { EntityId = 1, LevelId = level, PositionX = x, PositionY = y, Life = 64, LightRadius = 2 };

    [Fact]
    public void CyclingTheTypeStepsThroughTheMapsAndClosesAfterTheMinimap()
    {
        var map = new NativeAutomapView();
        map.CycleType();
        Assert.Equal((true, NativeAutomapType.Opaque, 50), (map.Open, map.Type, map.Scale));
        map.Zoom(1);
        map.CycleType();
        Assert.Equal((true, NativeAutomapType.Transparent, 75), (map.Open, map.Type, map.Scale));
        map.CycleType();
        Assert.Equal((true, NativeAutomapType.Minimap, 25), (map.Open, map.Type, map.Scale));
        map.Zoom(-1);
        Assert.Equal(25, map.Scale);
        map.Zoom(1);
        Assert.Equal(50, map.Scale);
        // Tab closes and opens the map without changing its type.
        map.Toggle();
        map.Toggle();
        Assert.Equal((true, NativeAutomapType.Minimap), (map.Open, map.Type));
        map.CycleType();
        Assert.Equal((false, NativeAutomapType.Opaque, 75), (map.Open, map.Type, map.Scale));
        Assert.Equal(new NativeUiRect(475, 5, 160, 80), NativeMinimap.Rect(640));
        Assert.Equal(8, NativeMinimap.Border(NativeMinimap.Rect(640)).Count());
    }

    [Fact]
    public void MinimapStrokesAreCutAtItsBox()
    {
        var box = new NativeUiRect(10, 10, 11, 6); // pixels 10..20 by 10..15
        Assert.Equal((12d, 12d, 14d, 13d), NativeMinimap.Clip(new(12, 12), new(14, 13), box));
        Assert.Equal((10d, 12d, 20d, 12d), NativeMinimap.Clip(new(0, 12), new(40, 12), box));
        Assert.Equal((12d, 10d, 12d, 15d), NativeMinimap.Clip(new(12, 30), new(12, 0), box) is var (x0, y0, x1, y1) ? (x0, y1, x1, y0) : default);
        Assert.Null(NativeMinimap.Clip(new(0, 0), new(5, 5), box));
        Assert.Null(NativeMinimap.Clip(new(21, 12), new(21, 12), box));
        Assert.Equal((20d, 15d, 20d, 15d), NativeMinimap.Clip(new(20, 15), new(20, 15), box));
    }
}
