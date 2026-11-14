using System.Text.Json;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeWeaponArrowPresentationTests
{
    [Theory]
    [InlineData(0U, NativeMissileGraphic.Arrow)]
    [InlineData(AuthoritativeEquipmentElementalDamageRules.FireArrowsFlag, NativeMissileGraphic.FireArrow)]
    [InlineData(AuthoritativeEquipmentElementalDamageRules.LightningArrowsFlag, NativeMissileGraphic.LightningArrow)]
    public void RealDeferredBowVolleyShowsItsSingleElementBeforeCollisionWithoutRollingItsDamage(uint flags, NativeMissileGraphic expected)
    {
        var shot = Shoot(flags); var plain = Shoot(0);
        Assert.NotNull(shot.Arrow.NativeWeaponArrow);
        Assert.Equal(0, shot.Arrow.ElementalFireDamage); Assert.Equal(0, shot.Arrow.ElementalLightningDamage);
        Assert.False(shot.Arrow.AttackHit); Assert.Equal(plain.Random, shot.Random);
        var neutral = Assert.Single(shot.Simulation.CapturePresentationSnapshot(shot.Player, shot.Tick).Projectiles);
        var plainNeutral = Assert.Single(plain.Simulation.CapturePresentationSnapshot(plain.Player, plain.Tick).Projectiles);
        Assert.Equal(JsonSerializer.Serialize(plainNeutral), JsonSerializer.Serialize(neutral));
        Assert.Equal((int)expected, neutral.NativeAnimation!.Graphic);
        Assert.Equal(expected == NativeMissileGraphic.Arrow ? 0 : 5, neutral.NativeAnimation.LightRadius);
        shot.Player.Equipment.Clear(); // Flight appearance comes from firing-time flags, not later equipment or a damage roll.
        Assert.Equal((int)expected, shot.Arrow.CaptureNativeAnimation()!.Graphic);
    }
    [Fact]
    public void DualElementSpectralArrowsRemainOnTheExistingGameplayPathWithoutAnExtraRandomDraw()
    {
        var shot = Shoot(AuthoritativeEquipmentElementalDamageRules.FireArrowsFlag | AuthoritativeEquipmentElementalDamageRules.LightningArrowsFlag);
        var plain = Shoot(0);
        Assert.Equal(plain.Random, shot.Random);
        Assert.Equal((int)NativeMissileGraphic.Arrow, shot.Arrow.CaptureNativeAnimation()!.Graphic);
    }
    [Fact]
    public void UnidentifiedMagicalBowDoesNotExposeAnInactiveElementalFlag()
    {
        var shot = Shoot(AuthoritativeEquipmentElementalDamageRules.FireArrowsFlag, identified: false);
        Assert.Equal((int)NativeMissileGraphic.Arrow, shot.Arrow.CaptureNativeAnimation()!.Graphic);
    }
    private static (DiabloSimulation Simulation, AuthoritativePlayerState Player, AuthoritativeProjectile Arrow, uint Random, ulong Tick) Shoot(uint flags, bool identified = true)
    {
        var actor = new NativeMonsterAnimationFixture().Target; actor.IsPetrified = true;
        var f = new NativeShrineTestFixture(5, 0, nativeActor: actor);
        var bow = f.Items.Definitions.First(AuthoritativeItemClassification.IsBow);
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 5).CreatePlayer();
        player.EntityId = 7; player.PositionX = 45; player.PositionY = 45;
        player.Equipment.Add(new(4, 42, AuthoritativeItemState.Empty with {
            ItemIndex = bow.NativeItemIndex, StableItemId = bow.ItemId, ItemType = bow.ItemType, ItemClass = bow.ItemClass,
            EquipLocation = bow.EquipLocation, StatFlag = true, Identified = identified, Magical = 1, Flags = flags,
            MinDamage = 1, MaxDamage = 1, Durability = 255, MaxDurability = 255,
        }));
        var result = f.Simulation.Execute(player, new DiabloAttackIntent(actor.EntityId), 1, [player]);
        Assert.True(result.Succeeded, $"The native bow aim was refused: {result.Failure}");
        ulong tick = 1;
        while (f.World.Projectiles.Count == 0 && tick < 64) f.Simulation.AdvanceTick(++tick, [player]);
        return (f.Simulation, player, Assert.Single(f.World.Projectiles.Values), f.Simulation.RandomState, tick);
    }
}
