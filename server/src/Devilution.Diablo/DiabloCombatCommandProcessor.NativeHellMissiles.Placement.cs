namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** missiles.cpp ProcessFireball: wall/transparency correction of position.tile and position.offset, after blast hits. */
    private void PositionNativeFireballExplosion(AuthoritativeProjectile p, IReadOnlyList<AuthoritativePlayerState> players)
    {
        var x = p.PositionX; var y = p.PositionY;
        var dx = x - p.StartX; var dy = y - p.StartY;
        var offsetX = (p.TraveledX >> 16) - (dx - dy) * 32;
        var offsetY = (p.TraveledY >> 16) - (dx + dy) * 16;
        var level = world.FindLevelGeometry(p.LevelId);
        var regions = level is { NativeTransparency.Count: > 0 } ? NativeFireballVisibleRegions(level, players) : null;
        bool Visible(int tx, int ty) => regions is null || level!.ContainsPosition(tx, ty)
            && regions[level.NativeTransparency[ty * level.Width + tx]];
        bool Solid(int tx, int ty) => world.ContainsPosition(p.LevelId, tx, ty) && !world.IsWalkable(p.LevelId, tx, ty);
        bool NorthSouthWall() => Visible(x, y + 1) && Solid(x, y + 1) || Visible(x, y - 1) && Solid(x, y - 1);
        bool EastWestWall() => Visible(x + 1, y) && Solid(x + 1, y) || Visible(x - 1, y) && Solid(x - 1, y);
        p.PrepareNativePresentation();
        p.NativePresentation!.HoldImpactLightTile(p);
        if (!Visible(x, y) || p.VelocityX < 0 && NorthSouthWall()) {
            p.PositionX++; p.PositionY++; offsetY -= 32;
        }
        if (p.VelocityY > 0 && EastWestWall()) offsetY -= 32;
        if (p.VelocityX > 0 && NorthSouthWall()) offsetX -= 32;
        p.NativeSpriteOffset = new(offsetX, offsetY);
    }

    /** lighting.cpp DoVision / markTransparentFn; the authoritative floor combines its active players' vision. */
    private static bool[] NativeFireballVisibleRegions(AuthoritativeLevel level, IReadOnlyList<AuthoritativePlayerState> players)
    {
        var regions = new bool[256];
        // ProcessVisionList keeps dead players' vision, including the viewer killed by this explosion.
        foreach (var player in players.Where(p => p.LevelId == level.LevelId
            && p.CombatMode is not (DiabloPlayerCombatMode.NewLevel or DiabloPlayerCombatMode.Quit))) {
            AuthoritativeCathedralNativeVision.Cast(new(player.PositionX, player.PositionY), Math.Clamp(player.LightRadius, 2, 15),
                _ => { }, point => {
                    if (!level.ContainsPosition(point.X, point.Y)) return;
                    var region = level.NativeTransparency[point.Y * level.Width + point.X];
                    if (region != 0) regions[region] = true;
                }, point => {
                    if (!level.ContainsPosition(point.X, point.Y)) return false;
                    var cell = point.Y * level.Width + point.X;
                    return level.NativePieceLayer.Count != 0 && level.NativePieceProperties.TryGetValue(level.NativePieceLayer[cell], out var flags)
                        ? (flags & AuthoritativeDunTileFlags.BlockLight) == 0 : !level.NativeVisionBlockedCells.Contains(cell);
                });
        }
        return regions;
    }
}
