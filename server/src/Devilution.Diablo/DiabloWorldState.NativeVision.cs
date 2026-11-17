namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    /** GameLogic commits ProcessVisionList after missiles; bootstrap a loaded floor before its first player update. */
    internal void ProcessNativeVision(IReadOnlyList<AuthoritativePlayerState> players, bool initializeOnly = false)
    {
        foreach (var level in projectedLevels.Values) {
            if (level.NativeTransparency.Count == 0) continue;
            var vision = FindLevelState(level.LevelId)?.NativeVision;
            if (vision is not null) {
                if (!initializeOnly) vision.Process(level, players);
                continue;
            }
            for (var i = 0; i < players.Count; i++) {
                if (!IsNativeViewer(players[i], level.LevelId)) continue;
                vision = new();
                vision.Process(level, players);
                LevelStateFor(level.LevelId).NativeVision = vision;
                break;
            }
        }
    }

    internal bool IsNativeTransparencyVisible(AuthoritativeLevel level, int x, int y)
        => level.NativeTransparency.Count == 0 || level.ContainsPosition(x, y)
            && FindLevelState(level.LevelId)?.NativeVision?.IsVisible(level.NativeTransparency[y * level.Width + x]) == true;

    /** Vision is derived from the restored end-of-tick players/geometry and never enters saves or gameplay hashes. */
    internal void ResetNativeVision()
    {
        foreach (var state in levelStates.Values) state.NativeVision = null;
    }

    // ProcessVisionList retains active dead players' vision, including a viewer killed by the current blast.
    private static bool IsNativeViewer(AuthoritativePlayerState player, uint level)
        => player.LevelId == level && player.CombatMode is not (DiabloPlayerCombatMode.NewLevel or DiabloPlayerCombatMode.Quit);

    private sealed class NativeTransparencyVision
    {
        private AuthoritativeLevel? geometry;
        private readonly List<(int X, int Y, int Radius)> viewers = [];
        private bool[]? visible;
        private bool dirty = true;

        internal void Process(AuthoritativeLevel level, IReadOnlyList<AuthoritativePlayerState> players)
        {
            dirty |= !ReferenceEquals(geometry, level);
            geometry = level;
            var count = 0;
            for (var i = 0; i < players.Count; i++) {
                var player = players[i];
                if (!IsNativeViewer(player, level.LevelId)) continue;
                var viewer = (player.PositionX, player.PositionY, Math.Clamp(player.LightRadius, 2, 15));
                if (count == viewers.Count) { viewers.Add(viewer); dirty = true; }
                else if (viewers[count] != viewer) { viewers[count] = viewer; dirty = true; }
                count++;
            }
            if (viewers.Count > count) { viewers.RemoveRange(count, viewers.Count - count); dirty = true; }
        }

        internal bool IsVisible(ushort region)
        {
            if (dirty) Rebuild();
            return visible![region];
        }

        /** lighting.cpp DoVision / markTransparentFn, using only the immutable geometry and value copies from the last pass. */
        private void Rebuild()
        {
            visible ??= new bool[256];
            Array.Clear(visible);
            var level = geometry!;
            foreach (var viewer in viewers) {
                AuthoritativeCathedralNativeVision.Cast(new(viewer.X, viewer.Y), viewer.Radius,
                    _ => { }, point => {
                        if (!level.ContainsPosition(point.X, point.Y)) return;
                        var region = level.NativeTransparency[point.Y * level.Width + point.X];
                        if (region != 0) visible[region] = true;
                    }, point => {
                        if (!level.ContainsPosition(point.X, point.Y)) return false;
                        var cell = point.Y * level.Width + point.X;
                        return level.NativePieceLayer.Count != 0 && level.NativePieceProperties.TryGetValue(level.NativePieceLayer[cell], out var flags)
                            ? (flags & AuthoritativeDunTileFlags.BlockLight) == 0 : !level.NativeVisionBlockedCells.Contains(cell);
                    });
            }
            dirty = false;
        }
    }
}
