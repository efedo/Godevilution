namespace Devilution.Diablo;

/** missiles.cpp SetMissAnim/SetMissDir and ProcessMissiles, advanced alongside the existing process function only. */
internal sealed partial class AuthoritativeNativeMissilePresentation
{
    private readonly uint initialDuration;
    private readonly uint cosmeticSeed;
    private int graphic = -1, direction, frame, frameTick, ticksPerFrame, frameCount;
    private bool reverse, delayed;
    private ulong? lastProcessed;
    private ulong age;
    private int previousGuardianState, previousPathIndex;
    internal bool Draw { get; private set; }
    internal bool HasGraphic => graphic >= 0;
    internal AuthoritativeNativeMissilePresentation(AuthoritativeProjectile p)
    {
        initialDuration = p.RemainingTicks;
        cosmeticSeed = unchecked(p.EntityId * 0x9e3779b9U ^ p.SourceEntityId * 0x85ebca6bU ^ p.SpellId ^ (uint)p.StartX * 977U ^ (uint)p.StartY);
        var selected = Select(p); SetAnimation(selected.Graphic, selected.Direction);
        if (graphic == (int)NativeMissileGraphic.Arrow) frame = Aim16(p);
        else if (p.Phase != AuthoritativeProjectilePhase.Impact && IsRandomStart(graphic)) frame = p.NativePresentationInitialFrame ?? CosmeticFrame(8, 0);
        Draw = IsDrawn(p); InitializeLight(p);
        previousGuardianState = p.GuardianState; previousPathIndex = p.PathIndex;
    }
    internal void BeforeProcess(AuthoritativeProjectile p)
    {
        delayed = p.ActivationDelayTicks != 0; moved = preservedLightOffset = false;
        processingTravel = p.Phase == AuthoritativeProjectilePhase.Travel;
        processingTileX = p.PositionX; processingTileY = p.PositionY;
        if (!delayed && !lightStarted) InitializeLight(p);
    }
    internal void AfterProcess(AuthoritativeProjectile p, ulong tick)
    {
        if (lastProcessed == tick) return;
        lastProcessed = tick;
        if (delayed) { Draw = false; return; }
        var previousGraphic = graphic; var previousFrame = frame; var previousDirection = direction;
        age++;
        UpdateLightOffset(p);
        var selected = Select(p);
        if (selected.Graphic != graphic || selected.Direction != direction) SetAnimation(selected.Graphic, selected.Direction);
        if (p.Behavior is AuthoritativeProjectileBehavior.BoneSpirit or AuthoritativeProjectileBehavior.Elemental
            && p.Phase == AuthoritativeProjectilePhase.Travel && p.PathIndex != previousPathIndex)
            SetAnimation(selected.Graphic, selected.Direction);
        previousPathIndex = p.PathIndex;
        // ProcessFireWall changes groups before testing its reverse interval and before the shared animation increment.
        if (p.Behavior == AuthoritativeProjectileBehavior.FireWallSegment && graphic == (int)NativeMissileGraphic.FireWall) {
            if (initialDuration >= 13 && p.RemainingTicks == initialDuration - 13) { SetAnimation(graphic, 1); frame = CosmeticFrame(11, 1); }
            if (p.RemainingTicks == frameCount - 1) { SetAnimation(graphic, 0); frame = 12; reverse = true; }
        }
        if (p.Behavior == AuthoritativeProjectileBehavior.FlameWaveSegment && age == 13) { SetAnimation((int)NativeMissileGraphic.FireWall, 1); frame = CosmeticFrame(11, 1); }
        if (p.Behavior == AuthoritativeProjectileBehavior.GuardianController) {
            if (initialDuration >= 15 && p.RemainingTicks == initialDuration - 15 || direction == 2 && p.GuardianState == 0)
                SetAnimation((int)NativeMissileGraphic.Guardian, 1);
            if (p.GuardianState > previousGuardianState) SetAnimation((int)NativeMissileGraphic.Guardian, 2);
            if (p.RemainingTicks == 14) { SetAnimation((int)NativeMissileGraphic.Guardian, 0); frame = 14; reverse = true; }
            previousGuardianState = p.GuardianState;
        }
        if (p.Behavior == AuthoritativeProjectileBehavior.InfernoSegment && initialDuration > 20 && age == initialDuration - 20)
            frame = 19; // ProcessInferno sets native frame 20, then ProcessMissiles wraps it to frame 1.
        UpdateLight(p, previousGraphic, previousFrame, previousDirection);
        if (ticksPerFrame != 0 && ++frameTick >= ticksPerFrame) {
            frameTick = 0; frame += reverse ? -1 : 1;
            if (frame >= frameCount) frame = 0;
            else if (frame < 0) frame = frameCount - 1;
        }
        Draw = IsDrawn(p);
    }
    internal DiabloProjectileAnimationState? Capture(AuthoritativeProjectile p)
    {
        if (graphic < 0) return null;
        var offset = PublishedLightOffset(p);
        // Older saves have no separate offset; native Charged Bolt impacts always clear it.
        var sprite = p.NativeSpriteOffset ?? (p.Phase == AuthoritativeProjectilePhase.Impact
            && p.NativeMonsterMissile?.Kind == AuthoritativeNativeMonsterMissileKind.ChargedBolt
                ? new DiabloProjectileSpriteOffset(0, 0) : (DiabloProjectileSpriteOffset?)null);
        return new(graphic, direction, frame, frameTick, ticksPerFrame, frameCount, reverse, Loop: true,
            LightRadius: lightRadius, LightOffsetX: offset.X, LightOffsetY: offset.Y, SpriteOffsetX: sprite?.X, SpriteOffsetY: sprite?.Y);
    }
    private void SetAnimation(int value, int group)
    {
        if (!NativeMissileGraphics.TryGet(value, out var d) || group < 0 || group >= d.Groups) {
            graphic = -1; frame = frameTick = ticksPerFrame = frameCount = direction = 0; reverse = false; return;
        }
        graphic = value; direction = group; frame = frameTick = 0;
        ticksPerFrame = d.Animated ? Math.Max(1, d.Delays[group]) : 0; frameCount = d.Lengths[group];
    }
    // Some visual-only random draws were omitted by the gameplay port. Derive these without touching its RNG.
    private int CosmeticFrame(int count, uint salt)
    {
        var value = cosmeticSeed ^ salt * 0x27d4eb2dU;
        value ^= value >> 16; value = unchecked(value * 0x7feb352dU); value ^= value >> 15;
        return (int)(value % (uint)count);
    }
    private bool IsDrawn(AuthoritativeProjectile p)
    {
        if (p.ActivationDelayTicks != 0) return false;
        // Regular missiles are drawn independently of PutMissile. Only Stone Curse explicitly enables its draw flag on shatter.
        if (p.Behavior == AuthoritativeProjectileBehavior.StoneCurse) return p.Phase == AuthoritativeProjectilePhase.Impact;
        return !IsHiddenController(p.Behavior);
    }
    internal static bool IsHiddenController(AuthoritativeProjectileBehavior behavior) => behavior is
        AuthoritativeProjectileBehavior.Lightning or AuthoritativeProjectileBehavior.ChainLightningBolt
        or AuthoritativeProjectileBehavior.FireWallController or AuthoritativeProjectileBehavior.LightningWallController
        or AuthoritativeProjectileBehavior.FlameWaveController or AuthoritativeProjectileBehavior.InfernoController
        or AuthoritativeProjectileBehavior.ChainLightningController or AuthoritativeProjectileBehavior.NovaController
        or AuthoritativeProjectileBehavior.ApocalypseController or AuthoritativeProjectileBehavior.RageController
        or AuthoritativeProjectileBehavior.RingOfFireController or AuthoritativeProjectileBehavior.ImmolationController
        or AuthoritativeProjectileBehavior.Phasing or AuthoritativeProjectileBehavior.Teleport or AuthoritativeProjectileBehavior.StoneCurse
        // Rhino/Gloom motion is already projected on the source monster's native sprite, not a second missile marker.
        or AuthoritativeProjectileBehavior.SnakeCharge or AuthoritativeProjectileBehavior.BatCharge;
    private static bool IsRandomStart(int graphic) => graphic is (int)NativeMissileGraphic.ChargedBolt or (int)NativeMissileGraphic.Lightning or (int)NativeMissileGraphic.ThinLightning;
    private static int Aim16(AuthoritativeProjectile p)
    {
        var targetX = p.TargetX; var targetY = p.TargetY;
        if (targetX == p.StartX && targetY == p.StartY) {
            ReadOnlySpan<int> x = [1, 0, -1, -1, -1, 0, 1, 1]; ReadOnlySpan<int> y = [1, 1, 1, 0, -1, -1, -1, 0];
            var dir = Math.Clamp(p.OriginalDirection, 0, 7); targetX += x[dir]; targetY += y[dir];
        }
        return NativeMissileGraphics.Direction16(p.StartX, p.StartY, targetX, targetY);
    }
    private (int Graphic, int Direction) Select(AuthoritativeProjectile p)
    {
        var impact = p.Phase == AuthoritativeProjectilePhase.Impact;
        NativeMissileGraphic g;
        switch (p.Behavior) {
        case AuthoritativeProjectileBehavior.WeaponArrow:
            g = p.NativeMissileId switch {
                "FireArrow" => NativeMissileGraphic.FireArrow,
                "LightningArrow" => NativeMissileGraphic.LightningArrow,
                _ => p.NativePresentationArrowGraphic ?? (p.ElementalLightningDamage > 0 ? NativeMissileGraphic.LightningArrow
                    : p.ElementalFireDamage > 0 ? NativeMissileGraphic.FireArrow : NativeMissileGraphic.Arrow),
            };
            if (impact) g = g switch { NativeMissileGraphic.LightningArrow => NativeMissileGraphic.ChargedBolt,
                NativeMissileGraphic.FireArrow => NativeMissileGraphic.MagmaBallExplosion, _ => g };
            break;
        case AuthoritativeProjectileBehavior.MonsterArrow: g = NativeMissileGraphic.Arrow; break;
        case AuthoritativeProjectileBehavior.ChargedBolt: case AuthoritativeProjectileBehavior.MonsterChargedBolt:
            g = impact ? NativeMissileGraphic.Lightning : NativeMissileGraphic.ChargedBolt; break;
        case AuthoritativeProjectileBehavior.Firebolt: g = impact ? NativeMissileGraphic.MagmaBallExplosion : NativeMissileGraphic.Fireball; break;
        case AuthoritativeProjectileBehavior.Fireball: case AuthoritativeProjectileBehavior.Elemental:
            g = impact ? NativeMissileGraphic.BigExplosion : p.Behavior == AuthoritativeProjectileBehavior.Elemental ? NativeMissileGraphic.Elemental : NativeMissileGraphic.Fireball; break;
        case AuthoritativeProjectileBehavior.HolyBolt: g = impact ? NativeMissileGraphic.HolyBoltExplosion : NativeMissileGraphic.HolyBolt; break;
        case AuthoritativeProjectileBehavior.BloodStar:
            if (p.NativeMonsterMissile is { } blood && NativeMissileGraphics.TryGet(blood.MissileId, out var bloodGraphic))
                g = (NativeMissileGraphic)bloodGraphic.Id;
            else g = impact ? NativeMissileGraphic.BloodStarExplosion : NativeMissileGraphic.BloodStar;
            break;
        case AuthoritativeProjectileBehavior.MonsterMagic:
            if (p.NativeMissileId == "Firebolt") g = impact ? NativeMissileGraphic.MagmaBallExplosion : NativeMissileGraphic.Fireball;
            else {
                if (!NativeMissileGraphics.TryGet(p.NativeMissileId, out var d)) return (-1, 0);
                g = (NativeMissileGraphic)d.Id;
            }
            if (impact) g = g switch {
                NativeMissileGraphic.Fireball => p.NativeMissileId == "Firebolt" ? NativeMissileGraphic.MagmaBallExplosion : NativeMissileGraphic.BigExplosion,
                NativeMissileGraphic.MagmaBall => NativeMissileGraphic.MagmaBallExplosion,
                NativeMissileGraphic.HolyBolt => NativeMissileGraphic.HolyBoltExplosion,
                NativeMissileGraphic.BloodStar => NativeMissileGraphic.BloodStarExplosion,
                NativeMissileGraphic.BloodStarBlue => NativeMissileGraphic.BloodStarBlueExplosion,
                NativeMissileGraphic.BloodStarRed => NativeMissileGraphic.BloodStarRedExplosion,
                NativeMissileGraphic.BloodStarYellow => NativeMissileGraphic.BloodStarYellowExplosion,
                _ => g,
            };
            break;
        case AuthoritativeProjectileBehavior.Acid: g = NativeMissileGraphic.Acid; break;
        case AuthoritativeProjectileBehavior.AcidSplat: g = NativeMissileGraphic.AcidSplat; break;
        case AuthoritativeProjectileBehavior.AcidPuddle: g = NativeMissileGraphic.AcidPuddle; break;
        case AuthoritativeProjectileBehavior.LightningSegment:
            g = p.NativeMissileId == "Lightning" || p.NativeTrapArrow is not null ? NativeMissileGraphic.Lightning : NativeMissileGraphic.ThinLightning; break;
        case AuthoritativeProjectileBehavior.Lightning:
            g = p.NativeMonsterMissile?.Kind == AuthoritativeNativeMonsterMissileKind.ThinLightningControl
                ? NativeMissileGraphic.ThinLightning : NativeMissileGraphic.Lightning;
            break;
        case AuthoritativeProjectileBehavior.ChainLightningBolt: case AuthoritativeProjectileBehavior.NovaBall:
            g = NativeMissileGraphic.Lightning; break;
        case AuthoritativeProjectileBehavior.FireWallSegment: case AuthoritativeProjectileBehavior.FlameWaveSegment:
            g = p.DamageType == AuthoritativeDamageType.Lightning ? NativeMissileGraphic.Lightning : NativeMissileGraphic.FireWall; break;
        case AuthoritativeProjectileBehavior.GuardianController: g = NativeMissileGraphic.Guardian; break;
        case AuthoritativeProjectileBehavior.BoneSpirit: return ((int)NativeMissileGraphic.BoneSpirit, impact ? 8 : Math.Clamp(p.OriginalDirection, 0, 7));
        case AuthoritativeProjectileBehavior.StoneCurse:
            return impact ? ((int)NativeMissileGraphic.StoneCurseShatter, 0) : (-1, 0);
        case AuthoritativeProjectileBehavior.InfernoSegment: g = NativeMissileGraphic.Inferno; break;
        case AuthoritativeProjectileBehavior.ApocalypseBoom:
            g = p.NativeMissileId == "DiabloApocalypseBoom" ? NativeMissileGraphic.DiabloApocalypseBoom : NativeMissileGraphic.ApocalypseBoom;
            break;
        case AuthoritativeProjectileBehavior.ResurrectionBeam: g = NativeMissileGraphic.Resurrect; break;
        case AuthoritativeProjectileBehavior.Flash: case AuthoritativeProjectileBehavior.FlashBottom: g = NativeMissileGraphic.FlashBottom; break;
        case AuthoritativeProjectileBehavior.FlashTop: g = NativeMissileGraphic.FlashTop; break;
        default: return (-1, 0);
        }
        if (!NativeMissileGraphics.TryGet((int)g, out var definition)) return (-1, 0);
        if (definition.Groups == 16) return ((int)g, Aim16(p));
        if (definition.Groups is 8 or 9) return ((int)g, Math.Clamp(p.OriginalDirection, 0, 7));
        if (g == NativeMissileGraphic.AcidPuddle) return ((int)g, p.NativeMonsterMissile?.Ending == true || impact ? 1 : 0);
        // ProcessFireWall/Guardian own their non-directional frame-group changes.
        return ((int)g, graphic == (int)g ? direction : 0);
    }
}
