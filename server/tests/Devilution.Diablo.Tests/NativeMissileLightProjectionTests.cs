using System.Text.Json;
using Xunit;
using Behavior = Devilution.Diablo.AuthoritativeProjectileBehavior;

namespace Devilution.Diablo.Tests;

public sealed class NativeMissileLightProjectionTests
{
    public static IEnumerable<object[]> Families => new (Behavior Behavior, string? Id, int Radius)[] {
        (Behavior.WeaponArrow, null, 0), (Behavior.MonsterArrow, "Arrow", 0),
        (Behavior.ChargedBolt, null, 5), (Behavior.MonsterChargedBolt, null, 5),
        (Behavior.Firebolt, null, 8), (Behavior.Fireball, null, 8), (Behavior.HolyBolt, null, 8), (Behavior.BloodStar, null, 8),
        (Behavior.BoneSpirit, null, 8), (Behavior.Elemental, null, 8), (Behavior.GuardianController, null, 1),
        (Behavior.FireWallSegment, null, 0), (Behavior.FlameWaveSegment, null, 0), (Behavior.InfernoSegment, null, 1),
        (Behavior.LightningSegment, null, 4), (Behavior.Lightning, null, 0), (Behavior.ChainLightningBolt, null, 0), (Behavior.NovaBall, null, 0),
        (Behavior.ApocalypseBoom, null, 0), (Behavior.ResurrectionBeam, null, 0), (Behavior.FlashBottom, null, 0), (Behavior.FlashTop, null, 0),
        (Behavior.Acid, "Acid", 0), (Behavior.AcidSplat, "AcidSplat", 0), (Behavior.AcidPuddle, "AcidPuddle", 0),
        (Behavior.MonsterMagic, "MagmaBall", 8), (Behavior.MonsterMagic, "MagmaBallExplosion", 0),
        (Behavior.MonsterMagic, "Lightning", 4), (Behavior.MonsterMagic, "BloodStarBlue", 8),
    }.Select(row => new object[] { row.Behavior, row.Id!, row.Radius });
    [Theory]
    [MemberData(nameof(Families))]
    public void EverySupportedFamilyStartsWithItsNativeAddLightRadius(Behavior behavior, string? id, int radius)
    {
        var p = Create(behavior, id); var before = JsonSerializer.Serialize(p);
        Assert.Equal(radius, p.CaptureNativeAnimation()!.LightRadius);
        Assert.Equal(before, JsonSerializer.Serialize(p));
    }
    [Fact]
    public void FireWallUsesTheNativeStartAndReverseLightCounterWhileFlameWaveRampsOnce()
    {
        int[] grow = [2,3,4,5,5,6,7,8,9,10,11,12];
        var wall = Create(Behavior.FireWallSegment, duration: 80);
        var wave = Create(Behavior.FlameWaveSegment, duration: 100);
        for (ulong tick = 1; tick < 80; tick++) {
            Step(wall, tick); Step(wave, tick);
            Assert.Equal(tick <= 12 ? grow[(int)tick - 1] : 12, wave.CaptureNativeAnimation()!.LightRadius);
            var expected = tick <= 12 ? grow[(int)tick - 1] : tick < 70 ? 12 : grow[80 - (int)tick];
            Assert.Equal(expected, wall.CaptureNativeAnimation()!.LightRadius);
        }
    }
    [Fact]
    public void GuardianClampsItsOwnLightCounterAndThenReversesItWithoutFollowingTheAttackFrame()
    {
        var p = Create(Behavior.GuardianController, duration: 80);
        for (ulong tick = 1; tick < 80; tick++) {
            Step(p, tick, () => { if (tick == 20) p.GuardianState = 3; else if (p.GuardianState > 0) p.GuardianState--; });
            Assert.Equal(tick < 66 ? Math.Min(15, (int)tick + 1) : 80 - (int)tick, p.CaptureNativeAnimation()!.LightRadius);
        }
    }
    [Fact]
    public void GenericExplosionUsesTheNativeNineToFourLightCurveBeforeTheFrameAdvance()
    {
        var p = Create(Behavior.MonsterMagic, "MagmaBallExplosion", 10); p.Phase = AuthoritativeProjectilePhase.Impact;
        Assert.Equal(0, p.CaptureNativeAnimation()!.LightRadius);
        int[] expected = [9,10,11,12,11,10,8,6,4];
        for (ulong tick = 1; tick <= 9; tick++) { Step(p, tick); Assert.Equal(expected[(int)tick - 1], p.CaptureNativeAnimation()!.LightRadius); }
    }
    [Theory]
    [InlineData(Behavior.Elemental, 2)] [InlineData(Behavior.BoneSpirit, 2)] [InlineData(Behavior.HolyBolt, 9)]
    public void ImpactLightUsesTheFrameShownToTheNativeProcessFunctionBeforeSharedAdvance(Behavior behavior, int expected)
    {
        var p = Create(behavior); Step(p, 1, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 7; });
        Assert.Equal(8, p.CaptureNativeAnimation()!.LightRadius);
        Step(p, 2); Assert.Equal(expected, p.CaptureNativeAnimation()!.LightRadius);
        Step(p, 3); Assert.Equal(expected + 1, p.CaptureNativeAnimation()!.LightRadius);
    }
    [Fact]
    public void FireballRetainsItsLastFlightFrameRadiusForTheWholeBigExplosion()
    {
        var p = Create(Behavior.Fireball);
        for (ulong tick = 1; tick <= 5; tick++) Step(p, tick);
        Step(p, 6, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 14; });
        Assert.Equal(6, p.CaptureNativeAnimation()!.LightRadius);
        for (ulong tick = 7; tick <= 17; tick++) { Step(p, tick); Assert.Equal(6, p.CaptureNativeAnimation()!.LightRadius); }
    }
    [Fact]
    public void ChargedBoltExpandsOnImpactAndInfernoUsesItsDelayedFoldedFrameRadius()
    {
        var charged = Create(Behavior.ChargedBolt); Assert.Equal(5, charged.CaptureNativeAnimation()!.LightRadius);
        Step(charged, 1, () => { charged.Phase = AuthoritativeProjectilePhase.Impact; charged.RemainingTicks = 8; });
        Step(charged, 2); Assert.Equal(8, charged.CaptureNativeAnimation()!.LightRadius);
        var inferno = Create(Behavior.InfernoSegment, duration: 25);
        for (ulong tick = 1; tick <= 17; tick++) {
            Step(inferno, tick);
            Assert.Equal(tick < 5 ? 1 : tick == 5 ? 4 : (int)tick - 5, inferno.CaptureNativeAnimation()!.LightRadius);
        }
    }
    [Fact]
    public void ElementalArrowsRetainFiveUntilImpactThenExpandFromTheirFrameAndLightningWallsEmitNothing()
    {
        var p = new AuthoritativeProjectile(100, 7, 0, 3, 5, 40, 41, 48, 49, 1, AuthoritativeDamageType.Fire, 0, 100) {
            Behavior = Behavior.WeaponArrow, ElementalFireDamage = 1,
        };
        Assert.Equal(5, p.CaptureNativeAnimation()!.LightRadius);
        Step(p, 1, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 8; });
        Assert.Equal(5, p.CaptureNativeAnimation()!.LightRadius);
        Step(p, 2); Assert.Equal(7, p.CaptureNativeAnimation()!.LightRadius);
        var wall = new AuthoritativeProjectile(101, 7, 0, 3, 5, 40, 41, 48, 49, 1, AuthoritativeDamageType.Lightning, 0, 100) { Behavior = Behavior.FireWallSegment };
        for (ulong tick = 1; tick <= 30; tick++) { Step(wall, tick); Assert.Equal(0, wall.CaptureNativeAnimation()!.LightRadius); }
    }
    [Fact]
    public void TrapFireArrowUsesTheNativeElementalArtAndLightWithoutAPlayerBowBonus()
    {
        var p = Create(Behavior.WeaponArrow, "FireArrow");
        Assert.Equal(((int)NativeMissileGraphic.FireArrow, 5), (p.CaptureNativeAnimation()!.Graphic, p.CaptureNativeAnimation()!.LightRadius));
        Step(p, 1, () => { p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 3; });
        Assert.Equal(((int)NativeMissileGraphic.MagmaBallExplosion, 5), (p.CaptureNativeAnimation()!.Graphic, p.CaptureNativeAnimation()!.LightRadius));
        Step(p, 2); Assert.Equal(7, p.CaptureNativeAnimation()!.LightRadius);
    }
    [Fact]
    public void DelayedActivationAndRepeatedPollsDoNotAdvanceOrCreateALightEarly()
    {
        var p = Create(Behavior.ChargedBolt); p.ActivationDelayTicks = 1;
        var before = p.CaptureNativeAnimation(); Assert.Equal(0, before!.LightRadius);
        Step(p, 1, () => p.ActivationDelayTicks = 0);
        Assert.Equal(before, p.CaptureNativeAnimation());
        Step(p, 2); Assert.Equal(5, p.CaptureNativeAnimation()!.LightRadius);
        var frame = p.CaptureNativeAnimation();
        for (var i = 0; i < 10; i++) Assert.Equal(frame, p.CaptureNativeAnimation());
    }
    private static AuthoritativeProjectile Create(Behavior behavior, string? id = null, uint duration = 100)
        => NativeMissileAnimationProjectionTests.Projectile(behavior, id, duration);
    private static void Step(AuthoritativeProjectile p, ulong tick, Action? change = null)
    {
        p.CaptureNativeAnimation(); p.NativePresentation!.BeforeProcess(p); p.RemainingTicks--;
        change?.Invoke(); var before = JsonSerializer.Serialize(p);
        p.NativePresentation.AfterProcess(p, tick); Assert.Equal(before, JsonSerializer.Serialize(p));
    }
}
