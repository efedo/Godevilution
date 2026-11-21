using Xunit;
using Behavior = Devilution.Diablo.AuthoritativeProjectileBehavior;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeMissileOracleCases
{
    private static readonly (int TraveledX, int TraveledY, int X, int Y)[] MovingLightCases = [
        (8 << 16, 0, 1, -1),
        (31 << 16, 0, 3, -3),
        (32 << 16, 0, -4, 4),
        (33 << 16, 0, -4, 4),
        (-32 << 16, 0, 4, -4),
        (0, 16 << 16, -4, -4),
        (0, -16 << 16, 4, 4),
        (0, 15 << 16, 3, 3),
        (0, -15 << 16, -3, -3),
        (100 << 16, 7 << 16, -2, -2),
        (-1, (-3 << 16) - 1, -1, 0),
        (65535, 0, 0, 0),
    ];

    [Fact]
    public void LightOffsetsCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(MovingLightUsesNativeIntegerSubtileOffsets), MovingLightCases, row => MovingLightUsesNativeIntegerSubtileOffsets(row.TraveledX, row.TraveledY, row.X, row.Y)),
            .. NativeOracleCaseTable.Rows(nameof(StationaryLightNeverInheritsTheSpritesParentOffset), new (Behavior behavior, string? id)[] {
                (Behavior.LightningSegment, null),
                (Behavior.MonsterMagic, "Lightning"),
                (Behavior.InfernoSegment, null),
                (Behavior.GuardianController, null),
                (Behavior.FireWallSegment, null),
                (Behavior.MonsterMagic, "MagmaBallExplosion"),
            }, row => StationaryLightNeverInheritsTheSpritesParentOffset(row.behavior, row.id)),
            new(nameof(AddLightStartsAtZeroEvenAfterMagmaBallsInitialTravelAndNewExplosionResetsIt), AddLightStartsAtZeroEvenAfterMagmaBallsInitialTravelAndNewExplosionResetsIt),
            new(nameof(ElementalArrowAndChargedBoltImpactKeepTheirLastLightOffsetIndependentlyOfSpritePlacement), ElementalArrowAndChargedBoltImpactKeepTheirLastLightOffsetIndependentlyOfSpritePlacement),
            new(nameof(FlameWavesFirstLightIsAllocatedAfterMovementThenLaterMovesUpdateItsOffset), FlameWavesFirstLightIsAllocatedAfterMovementThenLaterMovesUpdateItsOffset),
            .. NativeOracleCaseTable.Rows(nameof(MissilesWithoutNativeLightsNeverAcquireAnOffsetFromTheirSprite), new Behavior[] {
                Behavior.Acid,
                Behavior.AcidPuddle,
                Behavior.NovaBall,
                Behavior.WeaponArrow,
            }, row => MissilesWithoutNativeLightsNeverAcquireAnOffsetFromTheirSprite(row)),
            new(nameof(AProcessWithoutMovementDoesNotInferALightOffsetFromRetainedSpriteTravel), AProcessWithoutMovementDoesNotInferALightOffsetFromRetainedSpriteTravel),
            .. NativeOracleCaseTable.Rows(nameof(RetargetRebasingKeepsTheLastNativeMovementLightOffset), new Behavior[] {
                Behavior.Elemental,
                Behavior.BoneSpirit,
            }, row => RetargetRebasingKeepsTheLastNativeMovementLightOffset(row)),
            .. NativeOracleCaseTable.Rows(nameof(PublishedTilePlusOffsetMatchesNativeAbsoluteLightAcrossBothSidesOfATileBoundary), new (Behavior behavior, int direction, int offsetX, int offsetY, int absoluteX, int absoluteY)[] {
                (Behavior.Elemental, 1, -12, 12, 316, 332),
                (Behavior.Elemental, -1, 12, -12, 324, 324),
                (Behavior.Fireball, 1, -4, 4, 324, 324),
                (Behavior.Fireball, -1, 4, -4, 316, 332),
            }, row => PublishedTilePlusOffsetMatchesNativeAbsoluteLightAcrossBothSidesOfATileBoundary(row.behavior, row.direction, row.offsetX, row.offsetY, row.absoluteX, row.absoluteY)),
            .. NativeOracleCaseTable.Rows(nameof(ImpactWithoutChangeLightRetainsTheOldNativeLightTileUntilTheNextTick), new (Behavior behavior, string? id)[] {
                (Behavior.HolyBolt, null),
                (Behavior.WeaponArrow, "FireArrow"),
            }, row => ImpactWithoutChangeLightRetainsTheOldNativeLightTileUntilTheNextTick(row.behavior, row.id)),
            new(nameof(FasterHolyBoltImpactKeepsItsNativeLightTileAfterOvershootingTheBoundary), FasterHolyBoltImpactKeepsItsNativeLightTileAfterOvershootingTheBoundary),
            .. NativeOracleCaseTable.Rows(nameof(NativeTravelSpeedsKeepRebasedOffsetsWithinTheExistingSignedByteWireRange), new Behavior[] {
                Behavior.Elemental,
                Behavior.Fireball,
            }, row => NativeTravelSpeedsKeepRebasedOffsetsWithinTheExistingSignedByteWireRange(row)),
        ]);

    // Literal native UpdateMissilePos / screenToMissile / screenToLight cases, including signed truncation at tile boundaries.
    private static void MovingLightUsesNativeIntegerSubtileOffsets(int traveledX, int traveledY, int x, int y)
    {
        var p = Projectile(Behavior.Fireball);
        StepLightOffsets(p, 1, () => { p.TraveledX = traveledX; p.TraveledY = traveledY; });
        Assert.Equal((x, y), Offset(p));
    }
    private static void StationaryLightNeverInheritsTheSpritesParentOffset(Behavior behavior, string? id)
    {
        var p = Projectile(behavior, id); if (id == "MagmaBallExplosion") p.Phase = AuthoritativeProjectilePhase.Impact;
        p.TraveledX = 8 << 16; p.TraveledY = 3 << 16;
        Assert.Equal((0, 0), Offset(p));
        StepLightOffsets(p, 1); Assert.Equal((0, 0), Offset(p));
        StepLightOffsets(p, 2); Assert.Equal((0, 0), Offset(p));
    }
    private static void AddLightStartsAtZeroEvenAfterMagmaBallsInitialTravelAndNewExplosionResetsIt()
    {
        var magma = Projectile(Behavior.MonsterMagic, "MagmaBall"); magma.TraveledX = 8 << 16;
        Assert.Equal((0, 0), Offset(magma)); // AddMagmaBall calls UpdateMissilePos before allocating its light.
        StepLightOffsets(magma, 1); Assert.Equal((1, -1), Offset(magma));
        var bolt = Projectile(Behavior.Firebolt);
        StepLightOffsets(bolt, 1, () => bolt.TraveledX = 24 << 16); Assert.Equal((3, -3), Offset(bolt));
        StepLightOffsets(bolt, 2, () => bolt.Phase = AuthoritativeProjectilePhase.Impact);
        Assert.Equal((0, 0), Offset(bolt)); Assert.Equal(9, bolt.CaptureNativeAnimation()!.LightRadius);
    }
    private static void ElementalArrowAndChargedBoltImpactKeepTheirLastLightOffsetIndependentlyOfSpritePlacement()
    {
        var arrow = Projectile(Behavior.WeaponArrow, "FireArrow");
        var charged = Projectile(Behavior.ChargedBolt);
        foreach (var p in new[] { arrow, charged }) {
            StepLightOffsets(p, 1, () => p.TraveledX = 8 << 16); Assert.Equal((1, -1), Offset(p));
            StepLightOffsets(p, 2, () => { p.TraveledX = 24 << 16; p.Phase = AuthoritativeProjectilePhase.Impact; p.VelocityX = p.VelocityY = 0; });
            Assert.Equal((3, -3), Offset(p));
            StepLightOffsets(p, 3); Assert.Equal((3, -3), Offset(p)); // ChangeLight changes radius/tile, not its retained offset.
        }
    }
    private static void FlameWavesFirstLightIsAllocatedAfterMovementThenLaterMovesUpdateItsOffset()
    {
        var p = Projectile(Behavior.FlameWaveSegment);
        StepLightOffsets(p, 1, () => p.TraveledX = 8 << 16); Assert.Equal((0, 0), Offset(p));
        StepLightOffsets(p, 2, () => p.TraveledX = 16 << 16); Assert.Equal((2, -2), Offset(p));
        StepLightOffsets(p, 3, () => p.TraveledX = 32 << 16); Assert.Equal((-4, 4), Offset(p));
        var before = p.CaptureNativeAnimation();
        for (var i = 0; i < 10; i++) Assert.Equal(before, p.CaptureNativeAnimation());
    }
    private static void MissilesWithoutNativeLightsNeverAcquireAnOffsetFromTheirSprite(Behavior behavior)
    {
        var p = Projectile(behavior); StepLightOffsets(p, 1, () => p.TraveledX = 24 << 16);
        Assert.Equal((0, 0), Offset(p)); Assert.Equal(0, p.CaptureNativeAnimation()!.LightRadius);
    }
    private static void AProcessWithoutMovementDoesNotInferALightOffsetFromRetainedSpriteTravel()
    {
        var p = Projectile(Behavior.Fireball); p.TraveledX = 24 << 16;
        Assert.Equal((0, 0), Offset(p));
        p.NativePresentation!.BeforeProcess(p); p.NativePresentation.AfterProcess(p, 1);
        Assert.Equal((0, 0), Offset(p));
        StepLightOffsets(p, 2); Assert.Equal((3, -3), Offset(p));
    }
    private static void RetargetRebasingKeepsTheLastNativeMovementLightOffset(Behavior behavior)
    {
        var p = Projectile(behavior); p.CaptureNativeAnimation(); p.NativePresentation!.BeforeProcess(p);
        p.TraveledX = 24 << 16; p.NativePresentation.ObserveMovement();
        p.NativePresentation.PreserveLightOffset(p); p.TraveledX = p.TraveledY = 0; p.PathIndex++;
        p.NativePresentation.AfterProcess(p, 1); Assert.Equal((3, -3), Offset(p));
    }
    private static void PublishedTilePlusOffsetMatchesNativeAbsoluteLightAcrossBothSidesOfATileBoundary(
        Behavior behavior, int direction, int offsetX, int offsetY, int absoluteX, int absoluteY)
    {
        var p = Projectile(behavior);
        StepLightOffsets(p, 1, () => { p.TraveledX = direction * (32 << 16); p.PositionX += direction; p.PositionY -= direction; });
        Assert.Equal((offsetX, offsetY), Offset(p));
        Assert.Equal((absoluteX, absoluteY), (p.PositionX * 8 + offsetX, p.PositionY * 8 + offsetY));
        StepLightOffsets(p, 2, () => p.TraveledX = direction * (48 << 16));
        Assert.Equal((-2 * direction, 2 * direction), Offset(p)); // Elemental catches up on the following process call.
    }
    private static void ImpactWithoutChangeLightRetainsTheOldNativeLightTileUntilTheNextTick(Behavior behavior, string? id)
    {
        var p = Projectile(behavior, id);
        StepLightOffsets(p, 1, () => { p.TraveledX = 32 << 16; p.PositionX++; p.PositionY--; p.Phase = AuthoritativeProjectilePhase.Impact; });
        Assert.Equal((-12, 12), Offset(p));
        Assert.Equal((316, 332), (p.PositionX * 8 + Offset(p).X, p.PositionY * 8 + Offset(p).Y));
        StepLightOffsets(p, 2); Assert.Equal((-4, 4), Offset(p));
    }
    private static void FasterHolyBoltImpactKeepsItsNativeLightTileAfterOvershootingTheBoundary()
    {
        var p = Projectile(Behavior.HolyBolt);
        StepLightOffsets(p, 1, () => {
            p.TraveledX = 63 << 16; p.TraveledY = 11 << 16;
            p.PositionX++; p.PositionY--; p.Phase = AuthoritativeProjectilePhase.Impact;
        });
        Assert.Equal((-6, 11), Offset(p));
        Assert.Equal((322, 331), (p.PositionX * 8 + Offset(p).X, p.PositionY * 8 + Offset(p).Y));
        StepLightOffsets(p, 2); Assert.Equal((2, 3), Offset(p));
    }
    private static void NativeTravelSpeedsKeepRebasedOffsetsWithinTheExistingSignedByteWireRange(Behavior behavior)
    {
        foreach (var vx in new[] { -16, 0, 16 }) foreach (var vy in new[] { -8, 0, 8 }) {
            if (vx == 0 && vy == 0) continue;
            var p = Projectile(behavior);
            for (ulong tick = 1; tick <= 64; tick++) {
                var x = (int)tick * vx; var y = (int)tick * vy;
                var nx = 2 * y + x; var ny = 2 * y - x;
                StepLightOffsets(p, tick, () => {
                    p.TraveledX = x << 16; p.TraveledY = y << 16;
                    p.PositionX = p.StartX + (nx + (nx >= 0 ? 32 : -32)) / 64;
                    p.PositionY = p.StartY + (ny + (ny >= 0 ? 32 : -32)) / 64;
                });
                Assert.InRange(Offset(p).X, -12, 12); Assert.InRange(Offset(p).Y, -12, 12);
            }
        }
    }
    private static (int X, int Y) Offset(AuthoritativeProjectile p)
    {
        var a = p.CaptureNativeAnimation()!; return (a.LightOffsetX, a.LightOffsetY);
    }
    private static void StepLightOffsets(AuthoritativeProjectile p, ulong tick, Action? change = null)
        => StepLightRadius(p, tick, change, observeMovement: true);
}
