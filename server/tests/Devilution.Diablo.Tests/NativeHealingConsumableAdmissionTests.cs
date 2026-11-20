using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Native UseInvItem allows ordinary healing in combat; a delayed use cannot resurrect. */
public sealed class NativeHealingConsumableAdmissionTests
{
    private static readonly Lazy<AuthoritativeItemCatalog> Items = new(() => NativeShrineTestFixture.CreateProductionItemContent(true).Items);

    [Theory]
    [InlineData(2180U, 1U, false, DiabloPlayerCombatMode.Stand)]
    [InlineData(2180U, 1U, true, DiabloPlayerCombatMode.Stand)]
    [InlineData(2180U, 1153135800U, false, DiabloPlayerCombatMode.GotHit)]
    [InlineData(2180U, 1153135800U, true, DiabloPlayerCombatMode.GotHit)]
    [InlineData(2180U, 1U, false, DiabloPlayerCombatMode.Attack)]
    [InlineData(2180U, 1153135800U, true, DiabloPlayerCombatMode.Block)]
    [InlineData(2181U, 3992531776U, true, DiabloPlayerCombatMode.Attack)]
    public void RealPotionIdentityIsUsableFromInventoryAndBeltDuringNativeCombat(
        uint itemId, uint seed, bool belt, DiabloPlayerCombatMode mode)
    {
        var player = Player(itemId, seed, belt);
        player.CombatMode = mode;
        player.CombatModeEndTick = 20200;
        var random = new DiabloRandom(1);
        var expectedRandom = new DiabloRandom(1);
        if (itemId == 2180)
            expectedRandom.RandomIntLessThan((player.LifeMaximum >> 6) / 4);
        var processor = new DiabloStoreCommandProcessor(new StoreCatalog(), items: Items.Value, random: random);

        var result = processor.Execute(player, new DiabloUseConsumableIntent(Reference(itemId, belt)), 20176);

        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.InRange(player.Life, 3649, player.LifeMaximum);
        Assert.Empty(player.Inventory);
        Assert.Empty(player.Belt);
        Assert.Equal(mode, player.CombatMode);
        Assert.Equal(20200UL, player.CombatModeEndTick);
        Assert.Equal(expectedRandom.State, random.State);
    }

    [Theory]
    [InlineData(6498, DiabloPlayerCombatMode.Stand, true)]
    [InlineData(6498, DiabloPlayerCombatMode.GotHit, true)]
    [InlineData(0, DiabloPlayerCombatMode.Death, false)]
    public void RecordedThemeBeltHealIsAllowedUntilTheDeathTick(int life, DiabloPlayerCombatMode mode, bool accepted)
    {
        const uint itemId = 105, seed = 2095323838;
        var state = Items.Value.Generate(itemId, seed);
        var player = new AuthoritativePlayerState(0, 0, life, 0, 0, PlayerAttributesState.Zero, [],
            Enumerable.Repeat(-1, 40).ToArray(), [new BeltStoreItem(5, seed, state)],
            49, 47, 11776, 18, 6, 0) { CombatMode = mode };
        var processor = new DiabloStoreCommandProcessor(new StoreCatalog(), items: Items.Value);
        var result = processor.Execute(player, new DiabloUseConsumableIntent(new(DiabloPlayerItemLocation.Belt, 5, itemId)), 43410);
        Assert.Equal(accepted, result.Succeeded);
        if (accepted) {
            Assert.Empty(player.Belt);
            Assert.InRange(player.Life, life + 1, 11776);
        } else {
            Assert.Equal(DiabloRuleFailure.NotAllowed, result.Failure);
            Assert.Equal(seed, Assert.Single(player.Belt).ItemSeed);
            Assert.Equal(0, player.Life);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LethalDamageOneTickBeforePotionAdmissionRefusesWithoutConsumption(bool belt)
    {
        var player = Player(2180, 1, belt);
        player.Life = 0; // Recorded death at 20175, potion requested for 20176.
        player.CombatMode = DiabloPlayerCombatMode.Death;
        var random = new DiabloRandom(1);
        var processor = new DiabloStoreCommandProcessor(new StoreCatalog(), items: Items.Value, random: random);

        var result = processor.Execute(player, new DiabloUseConsumableIntent(Reference(2180, belt)), 20176);

        Assert.False(result.Succeeded);
        Assert.Equal(DiabloRuleFailure.NotAllowed, result.Failure);
        Assert.Equal(0, player.Life);
        Assert.Equal(1, player.Inventory.Count + player.Belt.Count);
        Assert.Equal(1U, random.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StaleSlotOrIdentityIsInvalidTargetRatherThanNotAllowed(bool belt)
    {
        var player = Player(2180, 1153135800, belt);
        var processor = new DiabloStoreCommandProcessor(new StoreCatalog(), items: Items.Value);
        foreach (var reference in new[] { Reference(2181, belt), Reference(2180, belt) with { Slot = 7 } }) {
            var result = processor.Execute(player, new DiabloUseConsumableIntent(reference), 20176);
            Assert.False(result.Succeeded);
            Assert.Equal(DiabloRuleFailure.InvalidTarget, result.Failure);
        }
        Assert.Equal(3648, player.Life);
        Assert.Equal(1, player.Inventory.Count + player.Belt.Count);
    }

    private static DiabloPlayerItemReference Reference(uint itemId, bool belt)
        => new(belt ? DiabloPlayerItemLocation.Belt : DiabloPlayerItemLocation.Inventory, 0, itemId);

    private static AuthoritativePlayerState Player(uint itemId, uint seed, bool belt)
    {
        var potion = Items.Value.Generate(itemId, seed);
        return new AuthoritativePlayerState(0, 0, 3648, 0, 0, PlayerAttributesState.Zero, [],
            Enumerable.Repeat(-1, 40).ToArray(), belt ? [new BeltStoreItem(0, seed, potion)] : [],
            64, 62, 14464, 24, 10, 0,
            inventory: belt ? [] : [new OwnedStoreItem(0, 0, seed, 50, 0, potion)]);
    }
}
