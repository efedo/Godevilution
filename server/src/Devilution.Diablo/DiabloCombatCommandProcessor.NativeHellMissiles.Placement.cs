namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** missiles.cpp ProcessFireball: wall/transparency correction of position.tile and position.offset, after blast hits. */
    private void PositionNativeFireballExplosion(AuthoritativeProjectile p)
    {
        var x = p.PositionX; var y = p.PositionY;
        var dx = x - p.StartX; var dy = y - p.StartY;
        var offsetX = (p.TraveledX >> 16) - (dx - dy) * 32;
        var offsetY = (p.TraveledY >> 16) - (dx + dy) * 16;
        var level = world.FindLevelGeometry(p.LevelId);
        bool Visible(int tx, int ty) => level is null || world.IsNativeTransparencyVisible(level, tx, ty);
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
}
