using Devilution.Protocol.V1;
using Devilution.Shared;

namespace Devilution.Client.Protocol;

/** Retained DoVision / ProcessVisionList state, derived only from admitted geometry and viewers. */
public sealed class NativeSceneVisibility
{
    private readonly record struct Viewer(uint Id, int X, int Y, int Radius, bool Local);
    private readonly List<Viewer> viewers = new(4);
    private readonly bool[] regions = new bool[256];
    private bool[] lit = [];
    private uint[] tileRegions = [];
    private byte[] blockers = [];
    private LevelGeometrySnapshot? geometry;
    private int width, height;
    private (int X, int Y)? diabloDeathTile;

    public bool IsLit(int x, int y) => geometry is null || Contains(x, y) && lit[y * width + x];
    public bool IsTransparent(int x, int y) => geometry is not null && Contains(x, y) && regions[tileRegions[y * width + x]];
    private bool Contains(int x, int y) => (uint)x < width && (uint)y < height;

    public bool Update(LevelGeometrySnapshot? next, IReadOnlyList<PlayerSnapshot> players, uint level, uint localId,
        (int X, int Y)? deathReveal = null)
    {
        if (level == 0 || next?.NativePieceLayer.Count == 0) next = null;
        var changed = diabloDeathTile != deathReveal;
        diabloDeathTile = deathReveal;
        if (!ReferenceEquals(geometry, next)) {
            changed = true;
            geometry = next;
            if (geometry is not null) {
                width = geometry.Width; height = geometry.Height;
                var cells = width * height;
                if (lit.Length != cells) { lit = new bool[cells]; blockers = new byte[cells]; tileRegions = new uint[cells]; }
                Array.Clear(blockers);
                var blocked = geometry.NativeVisionBlockedCells;
                for (var i = 0; i < blocked.Count; i++) blockers[blocked[i]] = 1;
                for (var i = 0; i < cells; i++)
                    tileRegions[i] = i < geometry.NativeTransparency.Count ? geometry.NativeTransparency[i] : 0;
            }
        }
        var count = 0;
        if (geometry is not null) {
            for (var i = 0; i < players.Count; i++) {
                var player = players[i];
                if (player.LevelId != level || player.EntityId != localId && player.CurrentAction?.Kind == PlayerActionKind.LevelTransition)
                    continue;
                var viewer = new Viewer(player.EntityId, player.PositionX, player.PositionY,
                    player.LightRadius is >= 2 and <= 15 ? player.LightRadius : 10, player.EntityId == localId);
                if (count == viewers.Count) { viewers.Add(viewer); changed = true; }
                else if (viewers[count] != viewer) { viewers[count] = viewer; changed = true; }
                count++;
            }
        }
        if (viewers.Count > count) { viewers.RemoveRange(count, viewers.Count - count); changed = true; }
        if (!changed || geometry is null) return changed;

        Array.Clear(regions); Array.Clear(lit);
        foreach (var viewer in viewers)
            NativeVision.Reveal(width, height, viewer.X, viewer.Y, viewer.Radius,
                blockers, tileRegions, viewer.Local ? lit : [], regions);
        // monsters.cpp DiabloDeath: DoVision reveals the scene without exploring the automap.
        if (deathReveal is { } diablo)
            NativeVision.Reveal(width, height, diablo.X, diablo.Y, NativeDiabloPresentation.DeathRadius,
                blockers, tileRegions, lit, regions);
        return true;
    }
}
