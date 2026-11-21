using System.Text.Json;
using Xunit;
using Behavior = Devilution.Diablo.AuthoritativeProjectileBehavior;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeMissileOracleCases
{
    [Fact]
    public void LightRadiusCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(EverySupportedFamilyStartsWithItsNativeAddLightRadius), Families.Where(row => row.Radius.HasValue),
                row => EverySupportedFamilyStartsWithItsNativeAddLightRadius(row.Behavior, row.Id, row.Radius!.Value)),
            new(nameof(FireWallUsesTheNativeStartAndReverseLightCounterWhileFlameWaveRampsOnce), FireWallUsesTheNativeStartAndReverseLightCounterWhileFlameWaveRampsOnce),
            new(nameof(GuardianClampsItsOwnLightCounterAndThenReversesItWithoutFollowingTheAttackFrame), GuardianClampsItsOwnLightCounterAndThenReversesItWithoutFollowingTheAttackFrame),
            new(nameof(GenericExplosionUsesTheNativeNineToFourLightCurveBeforeTheFrameAdvance), GenericExplosionUsesTheNativeNineToFourLightCurveBeforeTheFrameAdvance),
            .. NativeOracleCaseTable.Rows(nameof(ImpactLightUsesTheFrameShownToTheNativeProcessFunctionBeforeSharedAdvance), new (Behavior behavior, int expected)[] {
                (Behavior.Elemental, 2),
                (Behavior.BoneSpirit, 2),
                (Behavior.HolyBolt, 9),
            }, row => ImpactLightUsesTheFrameShownToTheNativeProcessFunctionBeforeSharedAdvance(row.behavior, row.expected)),
            new(nameof(FireballRetainsItsLastFlightFrameRadiusForTheWholeBigExplosion), FireballRetainsItsLastFlightFrameRadiusForTheWholeBigExplosion),
            new(nameof(ChargedBoltExpandsOnImpactAndInfernoUsesItsDelayedFoldedFrameRadius), ChargedBoltExpandsOnImpactAndInfernoUsesItsDelayedFoldedFrameRadius),
            new(nameof(ElementalArrowsRetainFiveUntilImpactThenExpandFromTheirFrameAndLightningWallsEmitNothing), ElementalArrowsRetainFiveUntilImpactThenExpandFromTheirFrameAndLightningWallsEmitNothing),
            new(nameof(TrapFireArrowUsesTheNativeElementalArtAndLightWithoutAPlayerBowBonus), TrapFireArrowUsesTheNativeElementalArtAndLightWithoutAPlayerBowBonus),
            new(nameof(DelayedActivationAndRepeatedPollsDoNotAdvanceOrCreateALightEarly), DelayedActivationAndRepeatedPollsDoNotAdvanceOrCreateALightEarly),
        ]);

    private static void EverySupportedFamilyStartsWithItsNativeAddLightRadius(Behavior behavior, string? id, int radius)
    {
        var p = Projectile(behavior, id); var before = JsonSerializer.Serialize(p);
        Assert.Equal(radius, p.CaptureNativeAnimation()!.LightRadius);
        Assert.Equal(before, JsonSerializer.Serialize(p));
    }
    private static void FireWallUsesTheNativeStartAndReverseLightCounterWhileFlameWaveRampsOnce()
    {
        int[] grow = [2,3,4,5,5,6,7,8,9,10,11,12];
        var wall = Projectile(Behavior.FireWallSegment, lifetime: 80);
        var wave = Projectile(Behavior.FlameWaveSegment, lifetime: 100);
        for (ulong tick = 1; tick < 80; tick++) {
            StepLightRadius(wall, tick); StepLightRadius(wave, tick);
            Assert.Equal(tick <= 12 ? grow[(int)tick - 1] : 12, wave.CaptureNativeAnimation()!.LightRadius);
            var expected = tick <= 12 ? grow[(int)tick - 1] : tick < 70 ? 12 : grow[80 - (int)tick];
            Assert.Equal(expected, wall.CaptureNativeAnimation()!.LightRadius);
        }
    }
    private static void GuardianClampsItsOwnLightCounterAndThenReversesItWithoutFollowingTheAttackFrame()
    {
        var p = Projectile(Behavior.GuardianController, lifetime: 80);
        for (ulong tick = 1; tick < 80; tick++) {
            StepLightRadius(p, tick, () => { if (tick == 20) p.GuardianState = 3; else if (p.GuardianState > 0) p.GuardianState--; });
            Assert.Equal(tick < 66 ? Math.Min(15, (int)tick + 1) : 80 - (int)tick, p.CaptureNativeAnimation()!.LightRadius);
        }
    }
    private static void GenericExplosionUsesTheNativeNineToFourLightCurveBeforeTheFrameAdvance()
    {
        var p = Projectile(Behavior.MonsterMagic, "MagmaBallExplosion", 10); p.Phase = AuthoritativeProjectilePhase.Impact;
        Assert.Equal(0, p.CaptureNativeAnimation()!.LightRadius);
        int[] expected = [9,10,11,12,11,10,8,6,4];
        for (ulong tick = 1; tick <= 9; tick++) { StepLightRadius(p, tick); Assert.Equal(expected[(int)tick - 1], p.CaptureNativeAnimation()!.LightRadius); }
    }
    private static void ImpactLightUsesTheFrameShownToTheNativeProcessFunctionBeforeSharedAdvance(Behavior behavior, int expected)
    {
        var p = Projectile(behavior); StepLightRadius(p, 1, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 7; });
        Assert.Equal(8, p.CaptureNativeAnimation()!.LightRadius);
        StepLightRadius(p, 2); Assert.Equal(expected, p.CaptureNativeAnimation()!.LightRadius);
        StepLightRadius(p, 3); Assert.Equal(expected + 1, p.CaptureNativeAnimation()!.LightRadius);
    }
    private static void FireballRetainsItsLastFlightFrameRadiusForTheWholeBigExplosion()
    {
        var p = Projectile(Behavior.Fireball);
        for (ulong tick = 1; tick <= 5; tick++) StepLightRadius(p, tick);
        StepLightRadius(p, 6, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 14; });
        Assert.Equal(6, p.CaptureNativeAnimation()!.LightRadius);
        for (ulong tick = 7; tick <= 17; tick++) { StepLightRadius(p, tick); Assert.Equal(6, p.CaptureNativeAnimation()!.LightRadius); }
    }
    private static void ChargedBoltExpandsOnImpactAndInfernoUsesItsDelayedFoldedFrameRadius()
    {
        var charged = Projectile(Behavior.ChargedBolt); Assert.Equal(5, charged.CaptureNativeAnimation()!.LightRadius);
        StepLightRadius(charged, 1, () => { charged.Phase = AuthoritativeProjectilePhase.Impact; charged.RemainingTicks = 8; });
        StepLightRadius(charged, 2); Assert.Equal(8, charged.CaptureNativeAnimation()!.LightRadius);
        var inferno = Projectile(Behavior.InfernoSegment, lifetime: 25);
        for (ulong tick = 1; tick <= 17; tick++) {
            StepLightRadius(inferno, tick);
            Assert.Equal(tick < 5 ? 1 : tick == 5 ? 4 : (int)tick - 5, inferno.CaptureNativeAnimation()!.LightRadius);
        }
    }
    private static void ElementalArrowsRetainFiveUntilImpactThenExpandFromTheirFrameAndLightningWallsEmitNothing()
    {
        var p = new AuthoritativeProjectile(100, 7, 0, 3, 5, 40, 41, 48, 49, 1, AuthoritativeDamageType.Fire, 0, 100) {
            Behavior = Behavior.WeaponArrow, ElementalFireDamage = 1,
        };
        Assert.Equal(5, p.CaptureNativeAnimation()!.LightRadius);
        StepLightRadius(p, 1, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 8; });
        Assert.Equal(5, p.CaptureNativeAnimation()!.LightRadius);
        StepLightRadius(p, 2); Assert.Equal(7, p.CaptureNativeAnimation()!.LightRadius);
        var wall = new AuthoritativeProjectile(101, 7, 0, 3, 5, 40, 41, 48, 49, 1, AuthoritativeDamageType.Lightning, 0, 100) { Behavior = Behavior.FireWallSegment };
        for (ulong tick = 1; tick <= 30; tick++) { StepLightRadius(wall, tick); Assert.Equal(0, wall.CaptureNativeAnimation()!.LightRadius); }
    }
    private static void TrapFireArrowUsesTheNativeElementalArtAndLightWithoutAPlayerBowBonus()
    {
        var p = Projectile(Behavior.WeaponArrow, "FireArrow");
        Assert.Equal(((int)NativeMissileGraphic.FireArrow, 5), (p.CaptureNativeAnimation()!.Graphic, p.CaptureNativeAnimation()!.LightRadius));
        StepLightRadius(p, 1, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 3; });
        Assert.Equal(((int)NativeMissileGraphic.MagmaBallExplosion, 5), (p.CaptureNativeAnimation()!.Graphic, p.CaptureNativeAnimation()!.LightRadius));
        StepLightRadius(p, 2); Assert.Equal(7, p.CaptureNativeAnimation()!.LightRadius);
    }
    private static void DelayedActivationAndRepeatedPollsDoNotAdvanceOrCreateALightEarly()
    {
        var p = Projectile(Behavior.ChargedBolt); p.ActivationDelayTicks = 1;
        var before = p.CaptureNativeAnimation(); Assert.Equal(0, before!.LightRadius);
        StepLightRadius(p, 1, () => p.ActivationDelayTicks = 0);
        Assert.Equal(before, p.CaptureNativeAnimation());
        StepLightRadius(p, 2); Assert.Equal(5, p.CaptureNativeAnimation()!.LightRadius);
        var frame = p.CaptureNativeAnimation();
        for (var i = 0; i < 10; i++) Assert.Equal(frame, p.CaptureNativeAnimation());
    }
    private static void StepLightRadius(AuthoritativeProjectile p, ulong tick, Action? change = null, bool observeMovement = false)
    {
        p.CaptureNativeAnimation();
        var presentation = p.NativePresentation!;
        presentation.BeforeProcess(p);
        p.RemainingTicks--;
        change?.Invoke();
        if (observeMovement)
            presentation.ObserveMovement();
        var before = JsonSerializer.Serialize(p);
        presentation.AfterProcess(p, tick);
        Assert.Equal(before, JsonSerializer.Serialize(p));
    }
}
