using System.Text.Json;
using Xunit;
using Behavior = Devilution.Diablo.AuthoritativeProjectileBehavior;

namespace Devilution.Diablo.Tests;

public sealed class NativeMissileLightOffsetTests
{
    // Literal native UpdateMissilePos / screenToMissile / screenToLight cases, including signed truncation at tile boundaries.
    [Theory]
    [InlineData(8 << 16, 0, 1, -1)] [InlineData(31 << 16, 0, 3, -3)]
    [InlineData(32 << 16, 0, -4, 4)] [InlineData(33 << 16, 0, -4, 4)]
    [InlineData(-32 << 16, 0, 4, -4)] [InlineData(0, 16 << 16, -4, -4)]
    [InlineData(0, -16 << 16, 4, 4)] [InlineData(0, 15 << 16, 3, 3)]
    [InlineData(0, -15 << 16, -3, -3)] [InlineData(100 << 16, 7 << 16, -2, -2)]
    [InlineData(-1, (-3 << 16) - 1, -1, 0)] [InlineData(65535, 0, 0, 0)]
    public void MovingLightUsesNativeIntegerSubtileOffsets(int traveledX, int traveledY, int x, int y)
    {
        var p = Create(Behavior.Fireball);
        Step(p, 1, () => { p.TraveledX = traveledX; p.TraveledY = traveledY; });
        Assert.Equal((x, y), Offset(p));
    }
    [Theory]
    [InlineData(Behavior.LightningSegment, null)] [InlineData(Behavior.MonsterMagic, "Lightning")]
    [InlineData(Behavior.InfernoSegment, null)] [InlineData(Behavior.GuardianController, null)]
    [InlineData(Behavior.FireWallSegment, null)] [InlineData(Behavior.MonsterMagic, "MagmaBallExplosion")]
    public void StationaryLightNeverInheritsTheSpritesParentOffset(Behavior behavior, string? id)
    {
        var p = Create(behavior, id); if (id == "MagmaBallExplosion") p.Phase = AuthoritativeProjectilePhase.Impact;
        p.TraveledX = 8 << 16; p.TraveledY = 3 << 16;
        Assert.Equal((0, 0), Offset(p));
        Step(p, 1); Assert.Equal((0, 0), Offset(p));
        Step(p, 2); Assert.Equal((0, 0), Offset(p));
    }
    [Fact]
    public void AddLightStartsAtZeroEvenAfterMagmaBallsInitialTravelAndNewExplosionResetsIt()
    {
        var magma = Create(Behavior.MonsterMagic, "MagmaBall"); magma.TraveledX = 8 << 16;
        Assert.Equal((0, 0), Offset(magma)); // AddMagmaBall calls UpdateMissilePos before allocating its light.
        Step(magma, 1); Assert.Equal((1, -1), Offset(magma));
        var bolt = Create(Behavior.Firebolt);
        Step(bolt, 1, () => bolt.TraveledX = 24 << 16); Assert.Equal((3, -3), Offset(bolt));
        Step(bolt, 2, () => bolt.Phase = AuthoritativeProjectilePhase.Impact);
        Assert.Equal((0, 0), Offset(bolt)); Assert.Equal(9, bolt.CaptureNativeAnimation()!.LightRadius);
    }
    [Fact]
    public void ElementalArrowAndChargedBoltImpactKeepTheirLastLightOffsetIndependentlyOfSpritePlacement()
    {
        var arrow = Create(Behavior.WeaponArrow, "FireArrow");
        var charged = Create(Behavior.ChargedBolt);
        foreach (var p in new[] { arrow, charged }) {
            Step(p, 1, () => p.TraveledX = 8 << 16); Assert.Equal((1, -1), Offset(p));
            Step(p, 2, () => { p.TraveledX = 24 << 16; p.Phase = AuthoritativeProjectilePhase.Impact; p.VelocityX = p.VelocityY = 0; });
            Assert.Equal((3, -3), Offset(p));
            Step(p, 3); Assert.Equal((3, -3), Offset(p)); // ChangeLight changes radius/tile, not its retained offset.
        }
    }
    [Fact]
    public void FlameWavesFirstLightIsAllocatedAfterMovementThenLaterMovesUpdateItsOffset()
    {
        var p = Create(Behavior.FlameWaveSegment);
        Step(p, 1, () => p.TraveledX = 8 << 16); Assert.Equal((0, 0), Offset(p));
        Step(p, 2, () => p.TraveledX = 16 << 16); Assert.Equal((2, -2), Offset(p));
        Step(p, 3, () => p.TraveledX = 32 << 16); Assert.Equal((-4, 4), Offset(p));
        var before = p.CaptureNativeAnimation();
        for (var i = 0; i < 10; i++) Assert.Equal(before, p.CaptureNativeAnimation());
    }
    [Theory]
    [InlineData(Behavior.Acid)] [InlineData(Behavior.AcidPuddle)] [InlineData(Behavior.NovaBall)] [InlineData(Behavior.WeaponArrow)]
    public void MissilesWithoutNativeLightsNeverAcquireAnOffsetFromTheirSprite(Behavior behavior)
    {
        var p = Create(behavior); Step(p, 1, () => p.TraveledX = 24 << 16);
        Assert.Equal((0, 0), Offset(p)); Assert.Equal(0, p.CaptureNativeAnimation()!.LightRadius);
    }
    [Fact]
    public void AProcessWithoutMovementDoesNotInferALightOffsetFromRetainedSpriteTravel()
    {
        var p = Create(Behavior.Fireball); p.TraveledX = 24 << 16;
        Assert.Equal((0, 0), Offset(p));
        p.NativePresentation!.BeforeProcess(p); p.NativePresentation.AfterProcess(p, 1);
        Assert.Equal((0, 0), Offset(p));
        Step(p, 2); Assert.Equal((3, -3), Offset(p));
    }
    [Theory]
    [InlineData(Behavior.Elemental)] [InlineData(Behavior.BoneSpirit)]
    public void RetargetRebasingKeepsTheLastNativeMovementLightOffset(Behavior behavior)
    {
        var p = Create(behavior); p.CaptureNativeAnimation(); p.NativePresentation!.BeforeProcess(p);
        p.TraveledX = 24 << 16; p.NativePresentation.ObserveMovement();
        p.NativePresentation.PreserveLightOffset(p); p.TraveledX = p.TraveledY = 0; p.PathIndex++;
        p.NativePresentation.AfterProcess(p, 1); Assert.Equal((3, -3), Offset(p));
    }
    [Theory]
    [InlineData(Behavior.Elemental, 1, -12, 12, 316, 332)]
    [InlineData(Behavior.Elemental, -1, 12, -12, 324, 324)]
    [InlineData(Behavior.Fireball, 1, -4, 4, 324, 324)]
    [InlineData(Behavior.Fireball, -1, 4, -4, 316, 332)]
    public void PublishedTilePlusOffsetMatchesNativeAbsoluteLightAcrossBothSidesOfATileBoundary(
        Behavior behavior, int direction, int offsetX, int offsetY, int absoluteX, int absoluteY)
    {
        var p = Create(behavior);
        Step(p, 1, () => { p.TraveledX = direction * (32 << 16); p.PositionX += direction; p.PositionY -= direction; });
        Assert.Equal((offsetX, offsetY), Offset(p));
        Assert.Equal((absoluteX, absoluteY), (p.PositionX * 8 + offsetX, p.PositionY * 8 + offsetY));
        Step(p, 2, () => p.TraveledX = direction * (48 << 16));
        Assert.Equal((-2 * direction, 2 * direction), Offset(p)); // Elemental catches up on the following process call.
    }
    [Theory]
    [InlineData(Behavior.HolyBolt, null)] [InlineData(Behavior.WeaponArrow, "FireArrow")]
    public void ImpactWithoutChangeLightRetainsTheOldNativeLightTileUntilTheNextTick(Behavior behavior, string? id)
    {
        var p = Create(behavior, id);
        Step(p, 1, () => { p.TraveledX = 32 << 16; p.PositionX++; p.PositionY--; p.Phase = AuthoritativeProjectilePhase.Impact; });
        Assert.Equal((-12, 12), Offset(p));
        Assert.Equal((316, 332), (p.PositionX * 8 + Offset(p).X, p.PositionY * 8 + Offset(p).Y));
        Step(p, 2); Assert.Equal((-4, 4), Offset(p));
    }
    [Fact]
    public void FasterHolyBoltImpactKeepsItsNativeLightTileAfterOvershootingTheBoundary()
    {
        var p = Create(Behavior.HolyBolt);
        Step(p, 1, () => {
            p.TraveledX = 63 << 16; p.TraveledY = 11 << 16;
            p.PositionX++; p.PositionY--; p.Phase = AuthoritativeProjectilePhase.Impact;
        });
        Assert.Equal((-6, 11), Offset(p));
        Assert.Equal((322, 331), (p.PositionX * 8 + Offset(p).X, p.PositionY * 8 + Offset(p).Y));
        Step(p, 2); Assert.Equal((2, 3), Offset(p));
    }
    [Theory]
    [InlineData(Behavior.Elemental)] [InlineData(Behavior.Fireball)]
    public void NativeTravelSpeedsKeepRebasedOffsetsWithinTheExistingSignedByteWireRange(Behavior behavior)
    {
        foreach (var vx in new[] { -16, 0, 16 }) foreach (var vy in new[] { -8, 0, 8 }) {
            if (vx == 0 && vy == 0) continue;
            var p = Create(behavior);
            for (ulong tick = 1; tick <= 64; tick++) {
                var x = (int)tick * vx; var y = (int)tick * vy;
                var nx = 2 * y + x; var ny = 2 * y - x;
                Step(p, tick, () => {
                    p.TraveledX = x << 16; p.TraveledY = y << 16;
                    p.PositionX = p.StartX + (nx + (nx >= 0 ? 32 : -32)) / 64;
                    p.PositionY = p.StartY + (ny + (ny >= 0 ? 32 : -32)) / 64;
                });
                Assert.InRange(Offset(p).X, -12, 12); Assert.InRange(Offset(p).Y, -12, 12);
            }
        }
    }
    private static AuthoritativeProjectile Create(Behavior behavior, string? id = null)
        => NativeMissileAnimationProjectionTests.Projectile(behavior, id);
    private static (int X, int Y) Offset(AuthoritativeProjectile p)
    {
        var a = p.CaptureNativeAnimation()!; return (a.LightOffsetX, a.LightOffsetY);
    }
    private static void Step(AuthoritativeProjectile p, ulong tick, Action? change = null)
    {
        p.CaptureNativeAnimation(); p.NativePresentation!.BeforeProcess(p); p.RemainingTicks--; change?.Invoke();
        p.NativePresentation.ObserveMovement();
        var before = JsonSerializer.Serialize(p); p.NativePresentation.AfterProcess(p, tick);
        Assert.Equal(before, JsonSerializer.Serialize(p));
    }
}
