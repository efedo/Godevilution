using Devilution.Protocol.V1;
using Devilution.Client.Protocol;
using static Devilution.Client.PresentationAssets.NativeMapFlags;

namespace Devilution.Client.PresentationAssets;

internal readonly record struct MapPoint(int X, int Y)
{
    public static MapPoint operator +(MapPoint a, MapPoint b) => new(a.X + b.X, a.Y + b.Y);
}

internal enum NativeMapDiscovery : byte { None, Old, Shrine, Party, Self }

/** Viewer discovery from admitted geometry, positions and native vision. */
internal sealed class NativeAutomapView
{
    private readonly Dictionary<uint, LevelView> levels = [];
    private Dictionary<uint, NativeMapDiscovery[]> discovery = [];
    private string? discoveryPath;
    private bool dirty;

    internal void Restore(string? path)
    {
        Reset();
        discoveryPath = path;
        if (path is not null) discovery = NativeAutomapSave.Read(path);
    }

    internal void Save()
    {
        if (!dirty || discoveryPath is null) return;
        NativeAutomapSave.Write(discoveryPath, discovery);
        dirty = false;
    }

    internal bool HasUnsavedDiscovery => dirty && discoveryPath is not null;
    private LevelView? active;
    internal bool Open { get; private set; }
    internal int Scale { get; private set; } = 50;
    internal MapPoint Pan { get; private set; }
    internal uint? Level => active?.Level;
    internal bool HasMap => active is not null;

    internal void Reset()
    {
        active = null;
        levels.Clear();
        discovery.Clear();
        discoveryPath = null;
        dirty = false;
        Pan = default;
        Open = false;
        Scale = 50;
    }

    internal void Toggle()
    {
        Open = !Open;
        if (Open) Pan = default;
    }

    internal void Close() => Open = false;
    internal void Zoom(int direction) => Scale = Math.Clamp(Scale + 25 * Math.Sign(direction), 25, 200);

    internal void Move(MapPoint direction, int viewerX, int viewerY)
    {
        var tile = WorldCell(viewerX, viewerY, Level == 0);
        Pan = new(Math.Clamp(Pan.X + direction.X, -tile.X, 39 - tile.X),
            Math.Clamp(Pan.Y + direction.Y, -tile.Y, 39 - tile.Y));
    }

    internal static MapPoint WorldCell(int x, int y, bool town = false)
    {
        var pad = town ? 8 : 16;
        return new((x - pad) / 2, (y - pad) / 2);
    }

    internal static MapPoint Project(int dx, int dy, int scale)
        => new((dx - dy) * (32 * scale / 100), (dx + dy) * (16 * scale / 100));

    internal bool Observe(LevelGeometrySnapshot? geometry, NativeUiAutomapData? map, PlayerSnapshot? self,
        IReadOnlyList<PlayerSnapshot> players)
    {
        if (geometry is null || map is null || self is null
            || map.TownTiles is null && AutomapTiles(geometry).Count != NativeAutomapTables.CellCount) {
            var cleared = active is not null;
            active = null;
            return cleared;
        }

        var level = self.LevelId;
        if (!levels.TryGetValue(level, out var view)) {
            if (!discovery.TryGetValue(level, out var cells)) discovery.Add(level, cells = new NativeMapDiscovery[NativeAutomapTables.CellCount]);
            levels.Add(level, view = new(level, map, cells));
        }
        var changed = !ReferenceEquals(active, view);
        if (changed) Pan = default;
        active = view;
        changed |= view.UseGeometry(geometry);
        var discovered = self.FullyExploredLevelIds.Contains(level) && view.RevealFromShrine();

        foreach (var player in players) {
            if (player.LevelId != level || player.Life <= 0 || player.CombatMode == PlayerCombatMode.NewLevel)
                continue;
            var local = player.EntityId == self.EntityId;
            if (!local && player.HostileMode) continue;
            if (level == 0) continue; // Town starts with its drawn street map already known.
            discovered |= view.ObservePlayer(player, local ? NativeMapDiscovery.Self : NativeMapDiscovery.Party);
        }
        dirty |= level != 0 && discovered;

        Move(default, self.PositionX, self.PositionY);
        return changed || discovered;
    }

    private static IReadOnlyList<uint> AutomapTiles(LevelGeometrySnapshot geometry)
        => geometry.NativeSetLevel is { } set ? set.AutomapTiles
            : geometry.NativeAutomapTiles.Count == 0 ? geometry.NativeMegaTileLayer : geometry.NativeAutomapTiles;

    internal NativeMapDiscovery Discovery(int x, int y) => active?.Discovery(x, y) ?? NativeMapDiscovery.None;
    internal NativeMapTile Tile(int x, int y) => active?.Tile(x, y) ?? default;
    internal NativeMapTile VisibleTile(int x, int y) => active?.VisibleTile(x, y) ?? default;

    private sealed class LevelView(uint level, NativeUiAutomapData map, NativeMapDiscovery[] discovered)
    {
        internal uint Level { get; } = level;
        private readonly Dictionary<uint, (int X, int Y, int Radius)> lastPlayerPositions = [];
        private LevelGeometrySnapshot? geometry;
        private HashSet<int> blockers = [];
        private bool fullyRevealed;

        internal bool UseGeometry(LevelGeometrySnapshot next)
        {
            if (ReferenceEquals(geometry, next)) return false;
            var different = geometry is null || geometry.Width != next.Width || geometry.Height != next.Height
                || !AutomapTiles(geometry).SequenceEqual(AutomapTiles(next));
            var nextBlockers = next.NativeVisionBlockedCells.Count != 0 ? next.NativeVisionBlockedCells : next.BlockedCells;
            var visionChanged = geometry is null || !blockers.SetEquals(nextBlockers);
            geometry = next;
            if (visionChanged) {
                blockers = nextBlockers.ToHashSet();
            }
            if (different || visionChanged) lastPlayerPositions.Clear();
            return different || visionChanged;
        }

        internal bool RevealFromShrine()
        {
            if (fullyRevealed) return false;
            fullyRevealed = true;
            for (var i = 0; i < discovered.Length; i++)
                if (discovered[i] < NativeMapDiscovery.Shrine) discovered[i] = NativeMapDiscovery.Shrine;
            return true;
        }

        internal bool ObservePlayer(PlayerSnapshot player, NativeMapDiscovery explorer)
        {
            var source = (X: player.PositionX, Y: player.PositionY, Radius: player.LightRadius is >= 2 and <= 15 ? player.LightRadius : 10);
            if (lastPlayerPositions.TryGetValue(player.EntityId, out var previous) && source == previous) return false;
            lastPlayerPositions[player.EntityId] = source;
            var changed = false;
            AuthoritativeNativeVisionVisibility.VisitVisibleCells(geometry!, source.X, source.Y, source.Radius, blockers, (x, y) => {
                if (x < 16 || y < 16) return;
                var cell = WorldCell(x, y);
                changed |= Discover(cell.X, cell.Y, explorer);
            });
            return changed;
        }

        internal NativeMapDiscovery Discovery(int x, int y) => !NativeAutomapTables.IsInside(x, y)
            ? NativeMapDiscovery.None : Level == 0 ? NativeMapDiscovery.Self : discovered[y * 40 + x];

        private bool Mark(int x, int y, NativeMapDiscovery explorer)
        {
            if (!NativeAutomapTables.IsInside(x, y)) return false;
            ref var cell = ref discovered[y * 40 + x];
            if (cell >= explorer) return false;
            cell = explorer;
            return true;
        }

        private NativeMapTile Raw(int x, int y)
        {
            if (!NativeAutomapTables.IsInside(x, y)) return default;
            var index = y * 40 + x;
            var id = map.TownTiles is { } town ? town[index] : AutomapTiles(geometry!)[index];
            return NativeAutomapTables.Tile(map.Definitions, id);
        }

        internal NativeMapTile Tile(int x, int y)
        {
            var tile = Raw(x, y);
            return tile.Type == NativeMapType.Corner && Raw(x - 1, y).Has(HorizontalArch) && Raw(x, y - 1).Has(VerticalArch)
                ? tile with { Type = NativeMapType.Diamond } : tile;
        }

        internal NativeMapTile VisibleTile(int x, int y)
        {
            if (x == -1 && Discovery(0, y) != NativeMapDiscovery.None
                && !(Raw(0, y - 1).Has(Dirt) && Raw(0, y).Has(Dirt) && Raw(0, y + 1).Has(Dirt)))
                return new(NativeMapType.None, Dirt);
            if (y == -1 && Discovery(x, 0) != NativeMapDiscovery.None
                && !(Raw(x - 1, 0).Has(Dirt) && Raw(x, 0).Has(Dirt) && Raw(x + 1, 0).Has(Dirt)))
                return new(NativeMapType.None, Dirt);
            return Discovery(x, y) != NativeMapDiscovery.None ? Tile(x, y) : default;
        }

        /** SetAutomapView propagates knowledge to the dirt cells adjoining an explored wall. */
        private bool Discover(int x, int y, NativeMapDiscovery explorer)
        {
            var changed = Mark(x, y, explorer);
            var tile = Tile(x, y);
            bool DirtAt(int i, int j) => Tile(i, j).Has(Dirt);
            bool DirtCorner(int i, int j) => DirtAt(i, j) && Tile(i, j).Type == NativeMapType.Corner;

            switch (tile.Type) {
            case NativeMapType.Cross:
            case NativeMapType.Vertical:
            case NativeMapType.Horizontal:
            case NativeMapType.FenceVertical:
            case NativeMapType.FenceHorizontal:
                var cross = tile.Type == NativeMapType.Cross;
                var vertical = tile.Type is NativeMapType.Vertical or NativeMapType.FenceVertical;
                if (tile.Has(Dirt)) {
                    if ((vertical || cross) && DirtCorner(x, y + 1)) changed |= Mark(x, y + 1, explorer);
                    if ((!vertical || cross) && DirtCorner(x + 1, y)) changed |= Mark(x + 1, y, explorer);
                    if (tile.Type == NativeMapType.FenceVertical && DirtAt(x, y - 1)) changed |= Mark(x, y - 1, explorer);
                    if (tile.Type == NativeMapType.FenceHorizontal && DirtAt(x - 1, y)) changed |= Mark(x - 1, y, explorer);
                } else {
                    if ((vertical || cross) && DirtAt(x - 1, y)) changed |= Mark(x - 1, y, explorer);
                    if ((!vertical || cross) && DirtAt(x, y - 1)) changed |= Mark(x, y - 1, explorer);
                    if (cross && DirtAt(x - 1, y - 1)) changed |= Mark(x - 1, y - 1, explorer);
                }
                break;
            }
            return changed;
        }
    }
}
