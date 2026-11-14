using System.Text.Json;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeMissileAnimationProjectionTests
{
    public static IEnumerable<object[]> Families => new (AuthoritativeProjectileBehavior Behavior, string? Id, NativeMissileGraphic Graphic, int Direction)[] {
        (AuthoritativeProjectileBehavior.WeaponArrow, null, NativeMissileGraphic.Arrow, 0),
        (AuthoritativeProjectileBehavior.MonsterArrow, "Arrow", NativeMissileGraphic.Arrow, 0),
        (AuthoritativeProjectileBehavior.ChargedBolt, null, NativeMissileGraphic.ChargedBolt, 0),
        (AuthoritativeProjectileBehavior.MonsterChargedBolt, null, NativeMissileGraphic.ChargedBolt, 0),
        (AuthoritativeProjectileBehavior.Firebolt, null, NativeMissileGraphic.Fireball, 0),
        (AuthoritativeProjectileBehavior.Fireball, null, NativeMissileGraphic.Fireball, 0),
        (AuthoritativeProjectileBehavior.HolyBolt, null, NativeMissileGraphic.HolyBolt, 0),
        (AuthoritativeProjectileBehavior.BloodStar, null, NativeMissileGraphic.BloodStar, 0),
        (AuthoritativeProjectileBehavior.BoneSpirit, null, NativeMissileGraphic.BoneSpirit, 0),
        (AuthoritativeProjectileBehavior.FireWallSegment, null, NativeMissileGraphic.FireWall, 0),
        (AuthoritativeProjectileBehavior.FlameWaveSegment, null, NativeMissileGraphic.FireWall, 0),
        (AuthoritativeProjectileBehavior.InfernoSegment, null, NativeMissileGraphic.Inferno, 0),
        (AuthoritativeProjectileBehavior.LightningSegment, null, NativeMissileGraphic.ThinLightning, 0),
        (AuthoritativeProjectileBehavior.NovaBall, null, NativeMissileGraphic.Lightning, 0),
        (AuthoritativeProjectileBehavior.ApocalypseBoom, null, NativeMissileGraphic.ApocalypseBoom, 0),
        (AuthoritativeProjectileBehavior.Elemental, null, NativeMissileGraphic.Elemental, 0),
        (AuthoritativeProjectileBehavior.GuardianController, null, NativeMissileGraphic.Guardian, 0),
        (AuthoritativeProjectileBehavior.ResurrectionBeam, null, NativeMissileGraphic.Resurrect, 0),
        (AuthoritativeProjectileBehavior.FlashBottom, null, NativeMissileGraphic.FlashBottom, 0),
        (AuthoritativeProjectileBehavior.FlashTop, null, NativeMissileGraphic.FlashTop, 0),
        (AuthoritativeProjectileBehavior.Acid, "Acid", NativeMissileGraphic.Acid, 0),
        (AuthoritativeProjectileBehavior.AcidSplat, "AcidSplat", NativeMissileGraphic.AcidSplat, 0),
        (AuthoritativeProjectileBehavior.AcidPuddle, "AcidPuddle", NativeMissileGraphic.AcidPuddle, 0),
        (AuthoritativeProjectileBehavior.MonsterMagic, "Firebolt", NativeMissileGraphic.Fireball, 0),
        (AuthoritativeProjectileBehavior.MonsterMagic, "MagmaBall", NativeMissileGraphic.MagmaBall, 0),
        (AuthoritativeProjectileBehavior.MonsterMagic, "MagmaBallExplosion", NativeMissileGraphic.MagmaBallExplosion, 0),
        (AuthoritativeProjectileBehavior.MonsterMagic, "Lightning", NativeMissileGraphic.Lightning, 0),
        (AuthoritativeProjectileBehavior.MonsterMagic, "BloodStar", NativeMissileGraphic.BloodStar, 0),
        (AuthoritativeProjectileBehavior.MonsterMagic, "BloodStarBlue", NativeMissileGraphic.BloodStarBlue, 0),
    }.Select(x => new object[] { x.Behavior, x.Id!, x.Graphic, x.Direction });

    [Theory]
    [MemberData(nameof(Families))]
    public void EveryBaseMissileFamilyCapturesItsNativeGraphicAndGroup(AuthoritativeProjectileBehavior behavior, string? id, NativeMissileGraphic graphic, int direction)
    {
        var p = Projectile(behavior, id); p.NativePresentationInitialFrame = 3;
        var state = p.CaptureNativeAnimation()!;
        Assert.Equal((int)graphic, state.Graphic); Assert.Equal(direction, state.Direction);
        Assert.True(NativeMissileGraphics.TryGet(state.Graphic, out var definition));
        Assert.Equal(definition.Lengths[direction], state.FrameCount);
        Assert.Equal(definition.Animated ? Math.Max(1, definition.Delays[direction]) : 0, state.TicksPerFrame);
        Assert.Equal(graphic is NativeMissileGraphic.ChargedBolt or NativeMissileGraphic.Lightning or NativeMissileGraphic.ThinLightning ? 3 : 0, state.Frame);
    }
    [Theory]
    [InlineData(AuthoritativeProjectileBehavior.Firebolt, NativeMissileGraphic.MagmaBallExplosion)]
    [InlineData(AuthoritativeProjectileBehavior.Fireball, NativeMissileGraphic.BigExplosion)]
    [InlineData(AuthoritativeProjectileBehavior.ChargedBolt, NativeMissileGraphic.Lightning)]
    [InlineData(AuthoritativeProjectileBehavior.HolyBolt, NativeMissileGraphic.HolyBoltExplosion)]
    [InlineData(AuthoritativeProjectileBehavior.BloodStar, NativeMissileGraphic.BloodStarExplosion)]
    [InlineData(AuthoritativeProjectileBehavior.Elemental, NativeMissileGraphic.BigExplosion)]
    public void ImpactSwitchResetsNativeFrameThenRunsTheSharedAnimationIncrement(AuthoritativeProjectileBehavior behavior, NativeMissileGraphic graphic)
    {
        var p = Projectile(behavior); p.CaptureNativeAnimation();
        p.NativePresentation!.BeforeProcess(p); p.Phase = AuthoritativeProjectilePhase.Impact; p.RemainingTicks = 8;
        p.NativePresentation.AfterProcess(p, 1); var state = p.CaptureNativeAnimation()!;
        Assert.Equal((int)graphic, state.Graphic); Assert.Equal(1, state.Frame); Assert.Equal(0, state.FrameTick);
        p.NativePresentation.AfterProcess(p, 1); Assert.Equal(state, p.CaptureNativeAnimation()); // Duplicate capture/process cannot advance twice.
    }
    [Fact]
    public void ArrowDirectionIsASetOfSixteenHeldFramesAndElementalArrowsUseTheirDirectionalSheets()
    {
        var p = Projectile(AuthoritativeProjectileBehavior.WeaponArrow); p.TargetX = p.StartX - 10; p.TargetY = p.StartY;
        Assert.Equal(6, p.CaptureNativeAnimation()!.Frame); Assert.Equal(0, p.CaptureNativeAnimation()!.TicksPerFrame);
        for (ulong tick = 1; tick < 40; tick++) { p.NativePresentation!.BeforeProcess(p); p.NativePresentation.AfterProcess(p, tick); }
        Assert.Equal(6, p.CaptureNativeAnimation()!.Frame);
        var fire = new AuthoritativeProjectile(17, 7, 0, 3, 5, 40, 41, 30, 41, 1, AuthoritativeDamageType.Fire, 0, 99) {
            Behavior = AuthoritativeProjectileBehavior.WeaponArrow, ElementalFireDamage = 1,
        };
        Assert.Equal(((int)NativeMissileGraphic.FireArrow, 6), (fire.CaptureNativeAnimation()!.Graphic, fire.CaptureNativeAnimation()!.Direction));
    }
    [Fact]
    public void RetargetingResetsTheNativeSheetEvenWhenItsCoarseDirectionStaysTheSame()
    {
        var p = Projectile(AuthoritativeProjectileBehavior.BoneSpirit); p.CaptureNativeAnimation();
        for (ulong tick = 1; tick <= 5; tick++) { p.NativePresentation!.BeforeProcess(p); p.NativePresentation.AfterProcess(p, tick); }
        Assert.Equal(5, p.CaptureNativeAnimation()!.Frame);
        p.NativePresentation!.BeforeProcess(p); p.PathIndex = 1; p.NativePresentation.AfterProcess(p, 6);
        Assert.Equal(1, p.CaptureNativeAnimation()!.Frame);
    }
    [Fact]
    public void FireWallStartsCyclesAndReversesAtNativeDurationBoundariesWithoutAnyGameplayDrawOrMutation()
    {
        var p = Projectile(AuthoritativeProjectileBehavior.FireWallSegment, lifetime: 80); p.CaptureNativeAnimation();
        for (ulong tick = 1; tick <= 70; tick++) {
            p.NativePresentation!.BeforeProcess(p); p.RemainingTicks--; var before = JsonSerializer.Serialize(p);
            p.NativePresentation.AfterProcess(p, tick);
            Assert.Equal(before, JsonSerializer.Serialize(p));
            var a = p.CaptureNativeAnimation()!;
            if (tick == 12) Assert.Equal((0, 12), (a.Direction, a.Frame));
            if (tick == 13) { Assert.Equal(1, a.Direction); Assert.False(a.Reverse); Assert.InRange(a.Frame, 0, 10); }
            if (p.RemainingTicks == 10) Assert.Equal((0, 11, true), (a.Direction, a.Frame, a.Reverse));
        }
    }
    [Fact]
    public void GuardianOpeningAttackIdleAndReverseClosingUseNativeGroups()
    {
        var p = Projectile(AuthoritativeProjectileBehavior.GuardianController, lifetime: 80); p.CaptureNativeAnimation();
        for (ulong tick = 1; tick <= 66; tick++) {
            p.NativePresentation!.BeforeProcess(p); p.RemainingTicks--; if (p.GuardianState > 0) p.GuardianState--;
            if (tick == 20) p.GuardianState = 3;
            p.NativePresentation.AfterProcess(p, tick); var a = p.CaptureNativeAnimation()!;
            if (tick == 15) Assert.Equal(1, a.Direction);
            if (tick == 20) Assert.Equal((2, 1), (a.Direction, a.Frame));
            if (tick == 23) Assert.Equal((1, 1), (a.Direction, a.Frame));
            if (tick == 66) Assert.Equal((0, 13, true), (a.Direction, a.Frame, a.Reverse));
        }
    }
    [Fact]
    public void AcidPuddleEndingAndBoneSpiritImpactUseTheirTerminalGroups()
    {
        var acid = Projectile(AuthoritativeProjectileBehavior.AcidPuddle); acid.CaptureNativeAnimation(); acid.Phase = AuthoritativeProjectilePhase.Impact;
        acid.NativePresentation!.BeforeProcess(acid); acid.NativePresentation.AfterProcess(acid, 1);
        Assert.Equal((1, 1, 4), (acid.CaptureNativeAnimation()!.Direction, acid.CaptureNativeAnimation()!.Frame, acid.CaptureNativeAnimation()!.FrameCount));
        var spirit = Projectile(AuthoritativeProjectileBehavior.BoneSpirit); spirit.Phase = AuthoritativeProjectilePhase.Impact;
        Assert.Equal((8, 8), (spirit.CaptureNativeAnimation()!.Direction, spirit.CaptureNativeAnimation()!.FrameCount));
    }
    [Fact]
    public void InfernoRemainsHiddenDuringNativeDelayAndStartsTheVisibleCycleOnItsFirstPutMissile()
    {
        var p = Projectile(AuthoritativeProjectileBehavior.InfernoSegment, lifetime: 25); p.CaptureNativeAnimation(); Assert.False(p.NativeDrawFlag);
        for (ulong tick = 1; tick <= 5; tick++) {
            p.NativePresentation!.BeforeProcess(p); p.RemainingTicks--; p.NativePresentation.AfterProcess(p, tick);
            Assert.Equal(tick == 5, p.NativeDrawFlag);
        }
        Assert.Equal(0, p.CaptureNativeAnimation()!.Frame);
    }
    [Fact]
    public void UnconsumedVisualRandomnessIsDerivedStablyAndNeverTouchesAuthorityOrHashes()
    {
        var a = Projectile(AuthoritativeProjectileBehavior.MonsterMagic, "Lightning");
        var b = Projectile(AuthoritativeProjectileBehavior.MonsterMagic, "Lightning");
        var before = JsonSerializer.Serialize(a); Assert.Equal(a.CaptureNativeAnimation(), b.CaptureNativeAnimation());
        Assert.Equal(before, JsonSerializer.Serialize(a));
        var fixture = new NativeMonsterAnimationFixture(); fixture.Simulation.WorldState.Projectiles.Add(a.EntityId, a);
        var randomBefore = fixture.Simulation.RandomState; var first = fixture.Capture();
        for (var i = 0; i < 10; i++) Assert.Equal(first.Projectiles[0].NativeAnimation, fixture.Capture((ulong)i).Projectiles[0].NativeAnimation);
        Assert.Equal(randomBefore, fixture.Simulation.RandomState);
        var json = JsonSerializer.Serialize(first); Assert.DoesNotContain("NativeAnimation", json);
    }
    [Fact]
    public void GameplayRecordIdentityExcludesOnlyLiveMissilePresentation()
    {
        var state = new DiabloProjectileState(100, 7, 0, 3, 5, 40, 41, 48, 49, 1, AuthoritativeDamageType.Fire, 0, 100);
        var live = state with { NativeAnimation = new(3, 0, 7, 0, 1, 8, false, true, LightRadius: 15), NativeDrawFlag = false };
        Assert.Equal(state, live); Assert.Equal(state.GetHashCode(), live.GetHashCode());
        Assert.Single(new HashSet<DiabloProjectileState> { state, live });
        Assert.NotEqual(state, live with { RemainingTicks = 99 });
        Assert.NotEqual(state, live with { ElementalLightningDamage = 1 });
    }
    [Fact]
    public void RealTickOwnerAdvancesMissilePresentationAndRestoreStartsOnlyACosmeticCursor()
    {
        var spells = new AuthoritativeSpellCatalog([new(3, 1, 0, 0, 0, 0)]);
        var simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) {
            FallbackWidth = 112, FallbackHeight = 112, Spells = spells,
        });
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 5).CreatePlayer(); player.EntityId = 7; player.PositionX = 40; player.PositionY = 41;
        var p = Projectile(AuthoritativeProjectileBehavior.InfernoSegment, lifetime: 20);
        simulation.WorldState.Projectiles.Add(p.EntityId, p);
        var first = Assert.Single(simulation.CapturePresentationSnapshot(player, 0).Projectiles).NativeAnimation!;
        simulation.AdvanceTick(1, [player]);
        var next = Assert.Single(simulation.CapturePresentationSnapshot(player, 1).Projectiles).NativeAnimation!;
        Assert.Equal((first.Frame + 1) % 20, next.Frame);
        var saved = simulation.CaptureSnapshot(player, 1);
        simulation.RestoreSnapshot(player, saved);
        var restored = Assert.Single(simulation.CapturePresentationSnapshot(player, 1).Projectiles).NativeAnimation!;
        Assert.Equal(0, restored.Frame); // Live-only cursors do not widen saves or change restored gameplay state.
    }
    internal static AuthoritativeProjectile Projectile(AuthoritativeProjectileBehavior behavior, string? id = null, uint lifetime = 100)
        => new(100, 7, 0, 3, 5, 40, 41, 48, 49, 1, AuthoritativeDamageType.Fire, 0, lifetime) {
            Behavior = behavior, NativeMissileId = id, OriginalDirection = 0,
        };
}
