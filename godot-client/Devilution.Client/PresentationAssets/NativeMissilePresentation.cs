using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Projects server cursors without keeping a second animation clock or allocating per draw. */
public static class NativeMissilePresentation
{
    public static bool TryResolve(NativeSpriteCatalog? catalog, ProjectileSnapshot p, string? hash, uint level,
        ulong snapshotTick, double tick, out NativeSpriteSelection selection, uint? nativeUniqueType = null)
    {
        selection = default;
        if (catalog is null || !NativeProjectileAnimationValidation.IsValid(p.NativeAnimation)) return false;
        int graphic, direction, frame;
        if (p.NativeAnimation is { } animation) {
            graphic = (int)animation.Graphic; direction = (int)animation.Direction;
            frame = Frame(animation, snapshotTick, tick, p.RemainingTicks);
        } else {
            // Compatibility with older servers: use their visual/phase/trajectory fields when art is available.
            graphic = LegacyGraphic(p); if (!NativeMissileGraphics.TryGet(graphic, out var data)) return false;
            direction = data.Groups == 16 ? NativeMissileGraphics.Direction16(p.StartX, p.StartY, p.TargetX, p.TargetY)
                : data.Groups is 8 or 9 ? Math.Clamp(p.OriginalDirection, 0, 7) : 0;
            if (graphic == (int)NativeMissileGraphic.BoneSpirit && p.Phase == 1) direction = 8;
            if (graphic == (int)NativeMissileGraphic.AcidPuddle && p.Phase == 1) direction = 1;
            var age = p.Phase == 1 ? Math.Max(0, p.ImpactLifetime - (long)p.RemainingTicks) : Math.Max(0, p.PathTicks);
            frame = graphic == (int)NativeMissileGraphic.Arrow ? NativeMissileGraphics.Direction16(p.StartX, p.StartY, p.TargetX, p.TargetY)
                : (int)(age / Math.Max(1, data.Delays[direction]) % data.Lengths[direction]);
        }
        return TryResolveGraphic(catalog, hash, level, graphic, direction, frame, out selection, nativeUniqueType);
    }

    /** InitCorpses uses StoneCurseShatter frame 11 (zero-based), regardless of monster type. */
    public static bool TryResolveStoneCorpse(NativeSpriteCatalog? catalog, string? hash, uint level, out NativeSpriteSelection selection, int frame = 11)
        => TryResolveGraphic(catalog, hash, level, (int)NativeMissileGraphic.StoneCurseShatter, 0, frame, out selection);

    private static bool TryResolveGraphic(NativeSpriteCatalog? catalog, string? hash, uint level, int graphic,
        int direction, int frame, out NativeSpriteSelection selection, uint? nativeUniqueType = null)
    {
        selection = default;
        if (catalog is null) return false;
        if (!NativeMissileGraphics.TryGet(graphic, out var definition) || direction < 0 || direction >= definition.Groups || nativeUniqueType > 99) return false;
        var kind = nativeUniqueType.HasValue ? "missile-unique" : "missile";
        var id = nativeUniqueType.HasValue ? checked(((int)nativeUniqueType.Value + 1) * 64 + graphic) : graphic;
        if (!catalog.TryGetClip(kind, id, hash, level, out var clip) || clip.Blend != "opaque") return false;
        var offset = definition.Offset(direction) + frame;
        if ((uint)offset >= clip.Frames.Count) return false;
        var region = clip.Frames[offset];
        if (region.Direction != direction || region.Frame != frame) return false;
        selection = new(clip, region); return true;
    }
    public static int Frame(ProjectileAnimationSnapshot a, ulong snapshotTick, double tick, uint remainingTicks = uint.MaxValue)
    {
        if (a.TicksPerFrame == 0) return (int)a.Frame;
        var elapsed = double.IsFinite(tick) ? Math.Max(0, tick - snapshotTick) : 0;
        elapsed = Math.Min(elapsed, Math.Max(0, (double)remainingTicks - 1));
        var advance = Math.Floor((a.FrameTick + elapsed) / a.TicksPerFrame);
        if (!a.Loop) return (int)Math.Clamp(a.Reverse ? a.Frame - advance : a.Frame + advance, 0, a.FrameCount - 1);
        var shift = advance % a.FrameCount;
        return (int)((a.Reverse ? a.Frame - shift + a.FrameCount : a.Frame + shift) % a.FrameCount);
    }
    /** DrawMissilePrivate uses opaque CLX pixels, optionally translated or light-shaded; never additive alpha. */
    public const string Compositing = "opaque";
    public static bool PreDraw(ProjectileSnapshot p) => p.NativeAnimation?.Graphic is (uint)NativeMissileGraphic.FlashTop or (uint)NativeMissileGraphic.AcidPuddle
        || p.NativeAnimation is null && p.NativeVisual is NativeProjectileVisual.FlashTop or NativeProjectileVisual.AcidPuddle;
    /** Share the renderer/light trajectory, including collision clamping and retained impact offsets. */
    public static ClientPresentationPosition Position(ProjectileSnapshot p, ulong snapshotTick, double tick, Snapshot? scene = null)
        => AuthoritativeProjectilePositionProjection.ResolvePresentation(p, snapshotTick, tick, scene);

    /** Native UpdateMissileRendererData retains the cell when stationary/disabled; otherwise screenToMissile rounds displacement. */
    public static (int X, int Y) RenderCell(ProjectileSnapshot p, ClientPresentationPosition position)
        => AuthoritativeProjectilePositionProjection.MovementDistribution(p) == NativeMissileMovement.Disabled
            || p.VelocityX == 0 && p.VelocityY == 0 ? (p.PositionX, p.PositionY)
            : (p.StartX + (int)Math.Round(position.X - p.StartX, MidpointRounding.AwayFromZero),
                p.StartY + (int)Math.Round(position.Y - p.StartY, MidpointRounding.AwayFromZero));
    private static int LegacyGraphic(ProjectileSnapshot p)
    {
        var impact = p.Phase == 1;
        if (p.NativeMissileId == "MagmaBallExplosion") return (int)NativeMissileGraphic.MagmaBallExplosion;
        return p.NativeVisual switch {
            NativeProjectileVisual.Arrow => (int)NativeMissileGraphic.Arrow,
            NativeProjectileVisual.Firebolt => (int)(impact ? NativeMissileGraphic.MagmaBallExplosion : NativeMissileGraphic.Fireball),
            NativeProjectileVisual.Fireball => (int)(impact ? NativeMissileGraphic.BigExplosion : NativeMissileGraphic.Fireball),
            NativeProjectileVisual.ChargedBolt => (int)(impact ? NativeMissileGraphic.Lightning : NativeMissileGraphic.ChargedBolt),
            NativeProjectileVisual.Lightning or NativeProjectileVisual.MonsterLightning or NativeProjectileVisual.LightningWall or NativeProjectileVisual.NovaBall or NativeProjectileVisual.ChainLightning => (int)NativeMissileGraphic.Lightning,
            NativeProjectileVisual.ThinLightning => (int)NativeMissileGraphic.ThinLightning,
            NativeProjectileVisual.HolyBolt => (int)(impact ? NativeMissileGraphic.HolyBoltExplosion : NativeMissileGraphic.HolyBolt),
            NativeProjectileVisual.BloodStar => (int)(impact ? NativeMissileGraphic.BloodStarExplosion : NativeMissileGraphic.BloodStar),
            NativeProjectileVisual.BoneSpirit => (int)NativeMissileGraphic.BoneSpirit,
            NativeProjectileVisual.FireWall or NativeProjectileVisual.FlameWave => (int)NativeMissileGraphic.FireWall,
            NativeProjectileVisual.FlashBottom => (int)NativeMissileGraphic.FlashBottom,
            NativeProjectileVisual.FlashTop => (int)NativeMissileGraphic.FlashTop,
            NativeProjectileVisual.ResurrectBeam => (int)NativeMissileGraphic.Resurrect,
            NativeProjectileVisual.Inferno => (int)NativeMissileGraphic.Inferno,
            NativeProjectileVisual.ApocalypseBoom => (int)NativeMissileGraphic.ApocalypseBoom,
            NativeProjectileVisual.Elemental => (int)(impact ? NativeMissileGraphic.BigExplosion : NativeMissileGraphic.Elemental),
            NativeProjectileVisual.Guardian => (int)NativeMissileGraphic.Guardian,
            NativeProjectileVisual.Acid => (int)NativeMissileGraphic.Acid,
            NativeProjectileVisual.AcidSplat => (int)NativeMissileGraphic.AcidSplat,
            NativeProjectileVisual.AcidPuddle => (int)NativeMissileGraphic.AcidPuddle,
            NativeProjectileVisual.MonsterMagmaBall => (int)(impact ? NativeMissileGraphic.MagmaBallExplosion : NativeMissileGraphic.MagmaBall),
            _ => -1,
        };
    }
}
