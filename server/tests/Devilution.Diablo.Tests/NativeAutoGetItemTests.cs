using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** inventory.cpp AutoGetItem with the default options: weapon hand (weapons only), then belt, then backpack. */
public sealed class NativeAutoGetItemTests
{
    private const uint ItemEntityId = 0x4000A000, LastBackpackFirstReplayVersion = 12;
    private const int Potion = 24;

    private sealed record Pickup(NativeShrineTestFixture Fixture, AuthoritativePlayerState Hero, DiabloWorldIntentResult Result)
    {
        public bool OnFloor => Fixture.World.WorldItems.ContainsKey(ItemEntityId);
    }

    private static Pickup PickUp(Func<NativeShrineTestFixture, AuthoritativeItemState> create, uint? replayVersion = null,
        bool fullPack = false, bool fullBelt = false, int attribute = 250, uint levelId = 5,
        (uint Slot, string Kind)[]? equipped = null)
    {
        var fixture = new NativeShrineTestFixture(5, 0, productionItemBindings: true);
        var stat = new PlayerAttributeState(attribute, attribute);
        var hero = new AuthoritativePlayerState(0, 0, 6000, 0, 0, new(stat, stat, stat, stat),
            (equipped ?? []).Select(item => new EquippedStoreItem(item.Slot, 500 + item.Slot, State(fixture, item.Kind))).ToArray(),
            Enumerable.Repeat(-1, 40).ToArray(), [], 60, 50, 6400, 1, levelId, 0, items: fixture.Items) { EntityId = 1 };
        var potion = State(fixture, "potion");
        if (fullPack)
            for (var cell = 0; cell < 40; cell++) {
                hero.InventoryGrid[cell] = cell;
                hero.Inventory.Add(new(0, 0, (uint)cell + 300, 1, 0, potion));
            }
        if (fullBelt)
            for (uint slot = 0; slot < 8; slot++) hero.Belt.Add(new(slot, slot + 400, potion));
        var state = create(fixture);
        fixture.World.AddWorldItem(new AuthoritativeWorldItem(ItemEntityId, levelId, 60, 49, 145, (uint)Math.Max(0, state.Value), state));
        fixture.Rules.SoundRandomReplayVersion = replayVersion;
        return new(fixture, hero, fixture.Rules.Execute(hero, new DiabloPickupWorldItemIntent(ItemEntityId), 2, [hero]));
    }

    private static AuthoritativeItemState State(NativeShrineTestFixture fixture, string kind)
    {
        bool Matches(AuthoritativeItemDefinition item) => kind switch {
            "potion" => item.NativeItemIndex == Potion,
            "sword" => item.ItemType == 1 && !AuthoritativeItemClassification.IsTwoHanded(item) && item.MinimumStrength > 0,
            "greatsword" => item.ItemType == 1 && AuthoritativeItemClassification.IsTwoHanded(item),
            "bow" => item.ItemType == 3,
            "staff" => item.ItemType == 10,
            "shield" => item.ItemType == 5,
            "helm" => item.ItemType == 7,
            "ring" => item.ItemType == 12,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var definition = fixture.Items.Definitions.Where(item => item.NativeItemIndex > 0).OrderBy(item => item.NativeItemIndex).First(Matches);
        return fixture.Items.Generate(definition.ItemId, 145) with { StatFlag = true };
    }

    [Theory]
    [InlineData("sword")]
    [InlineData("greatsword")]
    [InlineData("bow")]
    [InlineData("staff")]
    public void AWeaponGoesToEmptyHandsBeforeTheBackpack(string kind)
    {
        var pickup = PickUp(fixture => State(fixture, kind));
        Assert.True(pickup.Result.Succeeded);
        Assert.False(pickup.OnFloor);
        Assert.Equal(4U, Assert.Single(pickup.Hero.Equipment).Slot);
        Assert.Empty(pickup.Hero.Inventory);
    }

    [Fact]
    public void AnUnidentifiedWeaponIsStillEquipped()
    {
        var pickup = PickUp(fixture => State(fixture, "sword") with { Magical = 1, Identified = false });
        Assert.False(Assert.Single(pickup.Hero.Equipment).State.Identified);
    }

    /** autoEquipArmor, autoEquipHelms, autoEquipShields and autoEquipJewelry are off by default. */
    [Theory]
    [InlineData("shield")]
    [InlineData("helm")]
    [InlineData("ring")]
    public void OtherEquipmentGoesToTheBackpack(string kind)
    {
        var pickup = PickUp(fixture => State(fixture, kind));
        Assert.Empty(pickup.Hero.Equipment);
        Assert.Single(pickup.Hero.Inventory);
    }

    [Fact]
    public void AWeaponTheHeroCannotUseGoesToTheBackpack()
    {
        var pickup = PickUp(fixture => State(fixture, "sword"), attribute: 0);
        Assert.Empty(pickup.Hero.Equipment);
        Assert.False(Assert.Single(pickup.Hero.Inventory).State.StatFlag);
    }

    /** CanWield: the free hand takes a one-handed item of another class than the occupied one-handed hand. */
    [Theory]
    [InlineData("sword", 5u, "shield", 4u)]
    [InlineData("sword", 4u, "shield", 5u)]
    [InlineData("sword", 4u, "sword", null)]
    [InlineData("sword", 4u, "bow", null)]
    [InlineData("greatsword", 5u, "shield", null)]
    [InlineData("bow", 4u, "sword", null)]
    public void TheOccupiedHandDecidesWhetherAWeaponIsEquipped(string picked, uint slot, string worn, uint? expected)
    {
        var pickup = PickUp(fixture => State(fixture, picked), equipped: [(slot, worn)]);
        Assert.True(pickup.Result.Succeeded);
        Assert.Equal(expected is null ? [slot] : new[] { slot, expected.Value }.Order(), pickup.Hero.Equipment.Select(item => item.Slot).Order());
        Assert.Equal(expected is null ? 1 : 0, pickup.Hero.Inventory.Count);
    }

    [Theory]
    [InlineData(false, false, 1, 0)]
    [InlineData(true, false, 1, 0)]
    [InlineData(false, true, 0, 1)]
    public void APotionFillsTheBeltBeforeTheBackpack(bool fullPack, bool fullBelt, int belt, int pack)
    {
        var pickup = PickUp(fixture => State(fixture, "potion"), fullPack: fullPack, fullBelt: fullBelt);
        Assert.True(pickup.Result.Succeeded);
        Assert.Equal((fullBelt ? 8 : 0) + belt, pickup.Hero.Belt.Count);
        Assert.Equal((fullPack ? 40 : 0) + pack, pickup.Hero.Inventory.Count);
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(0u)]
    public void AFullHeroLeavesTheItemOnTheFloor(uint levelId)
    {
        var pickup = PickUp(fixture => State(fixture, "potion"), fullPack: true, fullBelt: true, levelId: levelId);
        Assert.Equal(DiabloRuleFailure.NotAllowed, pickup.Result.Failure);
        Assert.True(pickup.OnFloor);
        Assert.Null(pickup.Hero.HeldItem);
    }

    [Fact]
    public void ItemsDroppedInTownFollowTheSameOrder()
        => Assert.Single(PickUp(fixture => State(fixture, "potion"), levelId: 0).Hero.Belt);

    [Theory]
    [InlineData("potion")]
    [InlineData("sword")]
    public void OlderCommandLogsKeepTheBackpackFirst(string kind)
    {
        var pickup = PickUp(fixture => State(fixture, kind), LastBackpackFirstReplayVersion);
        Assert.Single(pickup.Hero.Inventory);
        Assert.Empty(pickup.Hero.Belt);
        Assert.Empty(pickup.Hero.Equipment);
        Assert.Single(PickUp(fixture => State(fixture, kind), LastBackpackFirstReplayVersion + 1) switch {
            var current when kind == "potion" => current.Hero.Belt.Select(item => item.Slot),
            var current => current.Hero.Equipment.Select(item => item.Slot),
        });
    }

    [Fact]
    public void GoldNeverUsesTheBelt()
    {
        var pickup = PickUp(fixture => {
            var gold = fixture.Items.Definitions.First(item => item.NativeItemIndex == 0);
            return fixture.Items.Generate(gold.ItemId, 145) with { Value = 48, IdentifiedValue = 48, StatFlag = true };
        });
        Assert.True(pickup.Result.Succeeded, pickup.Result.Failure?.ToString());
        Assert.Empty(pickup.Hero.Belt);
        Assert.Equal(48U, pickup.Hero.Gold);
    }
}
