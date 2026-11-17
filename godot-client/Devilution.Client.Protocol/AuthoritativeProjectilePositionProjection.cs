using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/** Native trajectory placement and reset boundaries for presented projectiles. */
public static class AuthoritativeProjectilePositionProjection
{
    public static ClientPresentationPosition ResolvePresentation(ProjectileSnapshot projectile, ulong snapshotTick, double presentationTick)
        => ResolvePresentation(projectile, snapshotTick, presentationTick, null);

    /** world_renderer.cpp UpdateMissileRendererData: one native tick of progress, backed off to the last valid tile. */
    public static ClientPresentationPosition ResolvePresentation(ProjectileSnapshot projectile, ulong snapshotTick, double presentationTick, Snapshot? scene)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        // Native can clear/correct impact position.offset independently of the retained traveled coordinates.
        if (projectile.Phase != 0 && projectile.NativeAnimation is { HasSpriteOffsetX: true, HasSpriteOffsetY: true } a)
            return new(projectile.PositionX + (2 * a.SpriteOffsetY + a.SpriteOffsetX) / 64d,
                projectile.PositionY + (2 * a.SpriteOffsetY - a.SpriteOffsetX) / 64d);
        // AddMissileExplosion retains its parent's offset/traveled position; impact animation does not advance it.
        if (projectile.Phase != 0 && (projectile.TraveledX != 0 || projectile.TraveledY != 0))
            return AtProgress(projectile, 0, out _);
        if (projectile.Phase != 0 || projectile.ActivationDelayTicks != 0
            || projectile.VelocityX == 0 && projectile.VelocityY == 0 && projectile.TraveledX == 0 && projectile.TraveledY == 0)
            return new(projectile.PositionX, projectile.PositionY);
        var movement = MovementDistribution(projectile);
        var elapsed = double.IsFinite(presentationTick)
            ? Math.Clamp(presentationTick - snapshotTick, 0, Math.Min(1, Math.Max(0, (double)projectile.RemainingTicks - 1))) : 0;
        var progress = movement == NativeMissileMovement.Disabled ? 0 : (int)(elapsed * 128);
        var point = AtProgress(projectile, progress, out var tile);
        if (progress == 0 || tile == (projectile.PositionX, projectile.PositionY)) return point;
        if (!CouldCollide(scene, projectile.LevelId, tile, movement == NativeMissileMovement.Blockable)) return point;
        // Native searches the previous tile, not a different path around an obstruction.
        while (progress > 0 && tile != (projectile.PositionX, projectile.PositionY))
            point = AtProgress(projectile, --progress, out tile);
        return point;
    }

    /** misdat.tsv movementDistribution; disabled effects may keep a parent's offset without moving again. */
    public static NativeMissileMovement MovementDistribution(ProjectileSnapshot value)
    {
        if (value.NativeMissileId.Length != 0) return value.NativeMissileId switch {
            "Arrow" or "Firebolt" or "Fireball" or "Rhino" or "MagmaBall" or "BloodStar" or "FireArrow" or "FireMan"
                or "Krull" or "ChargedBolt" or "HolyBolt" or "LightningArrow" or "Acid" or "BoneSpirit" => NativeMissileMovement.Blockable,
            "NovaBall" or "FlameWave" or "Elemental" => NativeMissileMovement.Unblockable,
            _ => NativeMissileMovement.Disabled,
        };
        return (AuthoritativeProjectileBehavior)value.Behavior switch {
            AuthoritativeProjectileBehavior.NovaBall or AuthoritativeProjectileBehavior.FlameWaveSegment or AuthoritativeProjectileBehavior.Elemental => NativeMissileMovement.Unblockable,
            AuthoritativeProjectileBehavior.WeaponArrow or AuthoritativeProjectileBehavior.MonsterArrow
                or AuthoritativeProjectileBehavior.ChargedBolt or AuthoritativeProjectileBehavior.MonsterChargedBolt
                or AuthoritativeProjectileBehavior.Firebolt or AuthoritativeProjectileBehavior.Fireball
                or AuthoritativeProjectileBehavior.HolyBolt or AuthoritativeProjectileBehavior.BloodStar
                or AuthoritativeProjectileBehavior.BoneSpirit or AuthoritativeProjectileBehavior.Acid
                or AuthoritativeProjectileBehavior.MonsterMagic => NativeMissileMovement.Blockable,
            _ => NativeMissileMovement.Disabled,
        };
    }

    /** UpdateMissilePositionForRendering / displacement.hpp screenToMissile, preserving signed integer rounding. */
    private static ClientPresentationPosition AtProgress(ProjectileSnapshot value, int progress, out (int X, int Y) tile)
    {
        var x = ((long)value.TraveledX + (long)value.VelocityX * progress / 128) >> 16;
        var y = ((long)value.TraveledY + (long)value.VelocityY * progress / 128) >> 16;
        var nx = 2 * y + x; var ny = 2 * y - x;
        tile = ((int)(value.StartX + (nx + (nx >= 0 ? 32 : -32)) / 64), (int)(value.StartY + (ny + (ny >= 0 ? 32 : -32)) / 64));
        return new(value.StartX + nx / 64d, value.StartY + ny / 64d);
    }

    /** CouldMissileCollide / IsMissileBlockedByTile: positive actor markers only, missile geometry, then object flags. */
    private static bool CouldCollide(Snapshot? scene, uint level, (int X, int Y) tile, bool actors)
    {
        LevelGeometrySnapshot? geometry = null;
        if (scene is not null)
            for (var i = 0; i < scene.LevelGeometry.Count; i++)
                if (scene.LevelGeometry[i].LevelId == level) { geometry = scene.LevelGeometry[i]; break; }
        // No collision view means the next tile is unknown; retain the already admitted tile.
        if (scene is null || geometry is null || tile.X < 0 || tile.Y < 0 || tile.X >= geometry.Width || tile.Y >= geometry.Height) return true;
        if (geometry.MissileBlockedCells.Contains(tile.Y * geometry.Width + tile.X)) return true;
        for (var i = 0; i < scene.Objects.Count; i++) {
            var value = scene.Objects[i];
            if (value.LevelId != level || value.Destroyed || !ObjectOccupies(value, tile)) continue;
            if (!value.MissilePassable) return true;
        }
        if (!actors) return false;
        for (var i = 0; i < scene.Monsters.Count; i++) {
            var value = scene.Monsters[i];
            if (value.LevelId == level && value.Alive && value.PositionX == tile.X && value.PositionY == tile.Y) return true;
        }
        // Player::startKill clears all dPlayer markers with FixPlrWalkTags, including the death tile.
        for (var i = 0; i < scene.Players.Count; i++) {
            var value = scene.Players[i];
            if (value.LevelId == level && value.Life > 0 && value.PositionX == tile.X && value.PositionY == tile.Y) return true;
        }
        for (var i = 0; i < scene.NativeTownResidents.Count; i++) {
            var value = scene.NativeTownResidents[i];
            if (value.LevelId == level && value.PositionX == tile.X && value.PositionY == tile.Y) return true;
        }
        return false;
    }

    // AddSarcophagus/AddLargeFountain/AddMushPatch also write negative object markers; FindObjectAtPosition includes them.
    private static bool ObjectOccupies(ObjectSnapshot value, (int X, int Y) tile)
    {
        var dx = tile.X - value.PositionX; var dy = tile.Y - value.PositionY;
        if (dx == 0 && dy == 0) return true;
        return value.NativeObjectId switch {
            48 or 108 => dx == 0 && dy == -1,
            76 or 81 or 94 => dx is >= -1 and <= 0 && dy is >= -1 and <= 0,
            _ => false,
        };
    }

    /** Returns true when a cached projectile position must snap to the next state. */
    public static bool RequiresPresentationReset(
        ProjectileSnapshot previous,
        ProjectileSnapshot next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);

        return previous.EntityId != next.EntityId
            || AuthoritativeEntityPositionProjection.RequiresLevelReset(
                previous.LevelId,
                next.LevelId)
            || previous.Phase != next.Phase
            || previous.Behavior != next.Behavior
            || previous.PresentationKind != next.PresentationKind
            || previous.NativeVisual != next.NativeVisual
            || previous.NativeMissileId != next.NativeMissileId;
    }
}

public enum NativeMissileMovement { Disabled, Blockable, Unblockable }
