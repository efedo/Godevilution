using Devilution.Domain.Inventory;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** inventory.cpp InvGetItem, CheckInvPaste and stash.cpp CheckStashPaste on the server's cursor item. */
public sealed class HeldItemPlacementTests
{
    private const uint ItemEntityId = 0x4000A000, HeldSeed = 145;
    private static readonly DiabloPlayerItemReference Held = new(DiabloPlayerItemLocation.Held, 0);
    private static readonly Lazy<NativeShrineTestFixture> Shared = new(() => new(5, 0, productionItemBindings: true));

    private static AuthoritativeItemCatalog Items => Shared.Value.Items;
    private static AuthoritativeCombatRules Rules { get; } = new(10, 1, 100);

    private static AuthoritativeItemState State(string kind)
    {
        bool Matches(AuthoritativeItemDefinition item) => kind switch {
            "potion" => item.NativeItemIndex == 24,
            "sword" => item.ItemType == 1 && AuthoritativeItemClassification.GetEquipmentSlotKind(item) == DiabloEquipmentSlotKind.Hand,
            "greatsword" => item.ItemType == 1 && AuthoritativeItemClassification.IsTwoHanded(item),
            "shield" => item is { ItemType: 5, InventoryWidth: 2, InventoryHeight: 2 },
            "helm" => item.ItemType == 7,
            "ring" => item.ItemType == 12,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var definition = Items.Definitions.Where(item => item.NativeItemIndex > 0).OrderBy(item => item.NativeItemIndex).First(Matches);
        return Items.Generate(definition.ItemId, HeldSeed) with { StatFlag = true };
    }

    private static OwnedStoreItem Owned(string kind, uint seed = HeldSeed) => new(0, 0, seed, 1, 0, State(kind));
    private static OwnedStoreItem Gold(uint value, uint seed = 900) => DiabloGoldInventory.CreateStack(seed, value, Rules, Items);

    private static (DiabloStoreCommandProcessor Processor, AuthoritativePlayerState Player) Create(OwnedStoreItem? held)
    {
        var stat = new PlayerAttributeState(250, 250);
        var player = new AuthoritativePlayerState(0, 0, 6000, 0, 0, new(stat, stat, stat, stat), [],
            Enumerable.Repeat(-1, 40).ToArray(), [], 60, 50, 6400, 1, 5, 0, items: Items) { EntityId = 1, HeldItem = held };
        return (new DiabloStoreCommandProcessor(new StoreCatalog(), combatRules: Rules, items: Items), player);
    }

    private static void Put(AuthoritativePlayerState player, OwnedStoreItem item, int cell)
    {
        InventoryGridLayout.Fill(player.InventoryGrid, cell, player.Inventory.Count, item.State.InventoryWidth, item.State.InventoryHeight);
        player.Inventory.Add(item);
        if (item.State.ItemType == 11) player.Gold += item.Price;
    }

    private static DiabloIntentResult Place(DiabloStoreCommandProcessor processor, AuthoritativePlayerState player,
        DiabloPlayerItemLocation location, uint slot, uint page = 0)
        => processor.Execute(player, new DiabloMoveItemIntent(Held, new(location, slot, 0, page)), 1);

    private static DiabloIntentResult Equip(DiabloStoreCommandProcessor processor, AuthoritativePlayerState player, uint slot)
        => processor.Execute(player, new DiabloAutoEquipItemIntent(Held, slot), 1);

    /** Every item the player owns, by seed, with gold counted by value. */
    private static string Possessions(AuthoritativePlayerState player)
    {
        var all = player.Inventory.Select(item => (item.ItemSeed, item.State))
            .Concat(player.Belt.Select(item => (item.ItemSeed, item.State)))
            .Concat(player.Equipment.Select(item => (item.ItemSeed, item.State)))
            .Concat(player.Stash.Select(item => (item.ItemSeed, item.State)))
            .Concat(player.HeldItem is { } held ? [(held.ItemSeed, held.State)] : []).ToArray();
        return string.Join(',', all.Where(item => item.State.ItemType != 11).Select(item => item.ItemSeed).Order())
            + ";" + (all.Where(item => item.State.ItemType == 11).Sum(item => item.State.Value) + player.StashGold);
    }

    private static void RequireLayout(AuthoritativePlayerState player)
    {
        for (var index = 0; index < player.Inventory.Count; index++)
            Assert.True(InventoryGridLayout.HasExactFootprint(player.InventoryGrid,
                InventoryGridLayout.FindAnchor(player.InventoryGrid, index), index,
                player.Inventory[index].State.InventoryWidth, player.Inventory[index].State.InventoryHeight));
        Assert.Equal(player.Inventory.Count, player.InventoryGrid.Where(cell => cell >= 0).Distinct().Count());
        Assert.Equal(player.Inventory.Where(item => item.State.ItemType == 11).Sum(item => item.State.Value), (long)player.Gold);
    }

    private static (NativeShrineTestFixture Fixture, AuthoritativePlayerState Hero, DiabloWorldIntentResult Result) PickUp(
        OwnedStoreItem floor, uint? version = null, Action<AuthoritativePlayerState>? prepare = null, uint levelId = 5)
    {
        var fixture = new NativeShrineTestFixture(5, 0, productionItemBindings: true);
        var (_, hero) = Create(null);
        hero.LevelId = levelId;
        prepare?.Invoke(hero);
        fixture.World.AddWorldItem(new AuthoritativeWorldItem(ItemEntityId, levelId, 60, 49, floor.ItemSeed, floor.Price, floor.State));
        fixture.Rules.SoundRandomReplayVersion = version;
        return (fixture, hero, fixture.Rules.Execute(hero, new DiabloPickupWorldItemIntent(ItemEntityId, ToCursor: true), 2, [hero]));
    }

    private static void FillPack(AuthoritativePlayerState hero)
    {
        for (var cell = 0; cell < 40; cell++) Put(hero, Owned("potion", (uint)cell + 300), cell);
    }

    [Theory]
    [InlineData("sword", false, 5u)]
    [InlineData("potion", false, 5u)]
    [InlineData("helm", true, 5u)]
    [InlineData("potion", true, 0u)]
    public void APickupToTheCursorSkipsEveryFreePlace(string kind, bool fullPack, uint levelId)
    {
        var (fixture, hero, result) = PickUp(Owned(kind), prepare: fullPack ? FillPack : null, levelId: levelId);
        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.Equal(HeldSeed, hero.HeldItem!.ItemSeed);
        Assert.False(fixture.World.WorldItems.ContainsKey(ItemEntityId));
        Assert.Empty(hero.Equipment);
        Assert.Empty(hero.Belt);
        Assert.Equal(fullPack ? 40 : 0, hero.Inventory.Count);
    }

    [Fact]
    public void OlderCommandLogsIgnoreTheCursorRequest()
    {
        var (_, hero, result) = PickUp(Owned("potion"), version: 12);
        Assert.True(result.Succeeded);
        Assert.Null(hero.HeldItem);
        Assert.Single(hero.Inventory);
    }

    /** InvGetItem: GoldAutoPlace first, and only what does not fit goes to the hand. */
    [Theory]
    [InlineData(false, 0u)]
    [InlineData(true, 700u)]
    public void GoldFillsTheBackpackAndOnlyTheRestIsHeld(bool nearlyFull, uint held)
    {
        var maximum = (uint)Rules.DeathGoldMaximumStack;
        var (fixture, hero, result) = PickUp(Gold(1000), prepare: hero => {
            if (!nearlyFull) return;
            for (var cell = 0; cell < 39; cell++) Put(hero, Owned("potion", (uint)cell + 300), cell);
            Put(hero, Gold(maximum - 300, 901), 39);
        });
        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.False(fixture.World.WorldItems.ContainsKey(ItemEntityId));
        Assert.Equal(held, hero.HeldItem?.Price ?? 0);
        RequireLayout(hero);
        Assert.Equal(nearlyFull ? maximum : 1000, hero.Gold);
    }

    [Fact]
    public void ASecondPickupDropsTheHeldItemOnTheFloor()
    {
        var (fixture, hero, result) = PickUp(Owned("helm"), prepare: hero => hero.HeldItem = Owned("sword", 77));
        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.Equal(HeldSeed, hero.HeldItem!.ItemSeed);
        Assert.Single(fixture.World.WorldItems.Values, item => item.ItemSeed == 77);
    }

    [Fact]
    public void APlacedItemSwapsWithTheOneItemUnderItsFootprint()
    {
        var (processor, player) = Create(Owned("shield"));
        Put(player, Owned("potion", 1), 0);
        Put(player, Owned("ring", 2), 11);
        Put(player, Owned("potion", 3), 15);
        // Two items lie under the shield's four cells, and column nine is too narrow for it.
        Assert.Equal(DiabloRuleFailure.NotAllowed, Place(processor, player, DiabloPlayerItemLocation.Inventory, 0).Failure);
        Assert.Equal(DiabloRuleFailure.InvalidTarget, Place(processor, player, DiabloPlayerItemLocation.Inventory, 9).Failure);
        Assert.Equal(DiabloRuleFailure.InvalidTarget, Place(processor, player, DiabloPlayerItemLocation.Inventory, 30).Failure);
        Assert.Equal(HeldSeed, player.HeldItem!.ItemSeed);
        // Only the bottom right cell is occupied, away from the target's own cell.
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Inventory, 4).Succeeded);
        Assert.Equal(3U, player.HeldItem!.ItemSeed);
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Inventory, 39).Succeeded);
        Assert.Null(player.HeldItem);
        RequireLayout(player);
    }

    [Fact]
    public void GoldMergesSwapsAndKeepsTheWalletInStep()
    {
        var maximum = (uint)Rules.DeathGoldMaximumStack;
        var (processor, player) = Create(Gold(1000));
        Put(player, Gold(maximum - 400, 901), 0);
        Put(player, Owned("potion", 1), 1);
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Inventory, 0).Succeeded);
        Assert.Equal((600U, maximum), (player.HeldItem!.Price, player.Gold));
        Assert.Equal(DiabloRuleFailure.NotAllowed, Place(processor, player, DiabloPlayerItemLocation.Inventory, 0).Failure);
        Assert.Equal(DiabloRuleFailure.NotAllowed, Place(processor, player, DiabloPlayerItemLocation.Belt, 0).Failure);
        // Gold over an item, then that item over the full pile.
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Inventory, 1).Succeeded);
        Assert.Equal((1U, maximum + 600), (player.HeldItem!.ItemSeed, player.Gold));
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Inventory, 0).Succeeded);
        Assert.Equal((maximum, 600U), (player.HeldItem!.Price, player.Gold));
        RequireLayout(player);
    }

    [Fact]
    public void BeltAndStashFollowTheirNativeRules()
    {
        var (processor, player) = Create(Owned("shield"));
        Assert.Equal(DiabloRuleFailure.NotAllowed, Place(processor, player, DiabloPlayerItemLocation.Belt, 0).Failure);
        Assert.Equal(DiabloRuleFailure.NotAllowed, Place(processor, player, DiabloPlayerItemLocation.Stash, 0).Failure);
        player.StashOpen = true;
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Stash, 33, page: 2).Succeeded);
        Assert.Null(player.HeldItem);
        player.HeldItem = Owned("potion", 1);
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Stash, 44, page: 2).Succeeded);
        Assert.Equal((HeldSeed, 44U), (player.HeldItem!.ItemSeed, Assert.Single(player.Stash).Cell));
        player.HeldItem = Gold(250);
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Stash, 0).Succeeded);
        Assert.Equal((250U, 0U), (player.StashGold, player.Gold));
        player.HeldItem = Owned("potion", 2);
        player.Belt.Add(new(3, 9, State("potion")));
        Assert.True(Place(processor, player, DiabloPlayerItemLocation.Belt, 3).Succeeded);
        Assert.Equal((9U, 2U), (player.HeldItem!.ItemSeed, Assert.Single(player.Belt).ItemSeed));
    }

    [Theory]
    [InlineData("helm", 0u, "", 0u, 0u)]
    [InlineData("helm", 0u, "0:helm", 0u, 500u)]
    [InlineData("ring", 2u, "1:ring,2:ring", 2u, 502u)]
    [InlineData("sword", 4u, "5:shield", 4u, 0u)]
    [InlineData("sword", 5u, "4:sword", 4u, 504u)] // One weapon only: it takes the other sword's hand.
    [InlineData("shield", 5u, "4:greatsword", 5u, 504u)]
    [InlineData("greatsword", 4u, "4:sword", 4u, 504u)]
    [InlineData("greatsword", 4u, "5:shield", 4u, 505u)]
    public void EquippingPutsTheDisplacedItemOnTheCursor(string held, uint slot, string worn, uint expected, uint displaced)
    {
        var (processor, player) = Create(Owned(held));
        Wear(player, worn);
        var before = Possessions(player);
        var equipped = Equip(processor, player, slot);
        Assert.True(equipped.Succeeded, $"{equipped.Failure} {State(held)}");
        Assert.Equal(expected, Assert.Single(player.Equipment, item => item.ItemSeed == HeldSeed).Slot);
        Assert.Equal(displaced, player.HeldItem?.ItemSeed ?? 0);
        Assert.Equal(before, Possessions(player));
    }

    /** ChangeTwoHandItem: the shield goes to the backpack and the weapon to the cursor; without room nothing happens. */
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATwoHandedWeaponOverFullHandsNeedsBackpackRoomForOneItem(bool fullPack)
    {
        var (processor, player) = Create(Owned("greatsword"));
        Wear(player, "4:sword,5:shield");
        if (fullPack) FillPack(player);
        var before = Possessions(player);
        var result = Equip(processor, player, 4);
        Assert.Equal(!fullPack, result.Succeeded);
        Assert.Equal(before, Possessions(player));
        RequireLayout(player);
        if (fullPack) {
            Assert.Equal(HeldSeed, player.HeldItem!.ItemSeed);
            Assert.Equal(2, player.Equipment.Count);
            return;
        }
        Assert.Equal(504U, player.HeldItem!.ItemSeed);
        Assert.Equal(505U, Assert.Single(player.Inventory).ItemSeed);
        Assert.Equal(4U, Assert.Single(player.Equipment).Slot);
    }

    [Fact]
    public void RefusedPlacementsChangeNothing()
    {
        var (processor, player) = Create(Owned("helm") with { State = State("helm") with { StatFlag = false } });
        Assert.Equal(DiabloRuleFailure.InvalidTarget, Equip(processor, player, 0).Failure);
        player.HeldItem = Owned("helm");
        Assert.Equal(DiabloRuleFailure.NotAllowed, Equip(processor, player, 1).Failure);
        Assert.Equal(DiabloRuleFailure.InvalidTarget, Place(processor, player, DiabloPlayerItemLocation.Equipment, 0).Failure);
        Assert.Equal(DiabloRuleFailure.InvalidTarget, processor.Execute(player, new DiabloMoveItemIntent(
            Held with { StableItemId = 0xFFFF }, new(DiabloPlayerItemLocation.Inventory, 0)), 1).Failure);
        player.Life = 0;
        Assert.Equal(DiabloRuleFailure.InvalidTarget, Place(processor, player, DiabloPlayerItemLocation.Inventory, 0).Failure);
        player.Life = 6000;
        processor.PlacesHeldItem = false;
        Assert.Equal(DiabloRuleFailure.InvalidTarget, Place(processor, player, DiabloPlayerItemLocation.Inventory, 0).Failure);
        processor.PlacesHeldItem = true;
        Assert.Equal(HeldSeed, player.HeldItem!.ItemSeed);
        player.HeldItem = null;
        Assert.Equal(DiabloRuleFailure.InvalidTarget, Place(processor, player, DiabloPlayerItemLocation.Inventory, 0).Failure);
        Assert.Empty(player.Inventory);
    }

    /** Whatever is clicked, accepted or refused, every item stays in exactly one place. */
    [Fact]
    public void RandomPlacementsNeverLoseOrDuplicateAnItem()
    {
        string[] kinds = ["potion", "sword", "greatsword", "shield", "helm", "ring"];
        var random = new Random(20261231);
        var accepted = 0;
        for (var round = 0; round < 40; round++) {
            var (processor, player) = Create(Owned(kinds[round % kinds.Length], 1));
            player.StashOpen = true;
            for (uint seed = 2; seed < 14; seed++) {
                var item = seed % 5 == 0 ? Gold((uint)random.Next(1, 5000), seed) : Owned(kinds[random.Next(kinds.Length)], seed);
                var cell = InventoryGridLayout.FindNativePlacement(player.InventoryGrid, item.State.InventoryWidth, item.State.InventoryHeight);
                if (cell >= 0) Put(player, item, cell);
            }
            var before = Possessions(player);
            for (var step = 0; step < 200; step++) {
                if (player.HeldItem is null && player.Inventory.Count != 0) {
                    // Lift something again, as a pickup would.
                    var lifted = player.Inventory[^1];
                    if (lifted.State.ItemType == 11) player.Gold -= lifted.Price;
                    player.Inventory.RemoveAt(player.Inventory.Count - 1);
                    InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, player.Inventory.Count);
                    player.HeldItem = lifted;
                }
                var result = random.Next(4) switch {
                    0 => Place(processor, player, DiabloPlayerItemLocation.Inventory, (uint)random.Next(42)),
                    1 => Place(processor, player, DiabloPlayerItemLocation.Belt, (uint)random.Next(9)),
                    2 => Place(processor, player, DiabloPlayerItemLocation.Stash, (uint)random.Next(101), (uint)random.Next(2)),
                    _ => Equip(processor, player, (uint)random.Next(7)),
                };
                if (result.Succeeded) accepted++;
                Assert.Equal(before, Possessions(player));
                RequireLayout(player);
            }
        }
        Assert.True(accepted > 500, $"Only {accepted} placements were accepted.");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(13u, true)]
    [InlineData(12u, false)]
    public void AHeldItemMovesWithTheHeroToANewGame(uint? version, bool kept)
    {
        var source = new NativeShrineTestFixture(5, 0, productionItemBindings: true);
        var (_, hero) = Create(Owned("sword"));
        var saved = source.Simulation.CapturePlayerState(hero);
        var target = new NativeShrineTestFixture(5, 0, productionItemBindings: true);
        if (version is { } replay) target.Simulation.UseSoundRandomForReplay(replay);
        var (_, fresh) = Create(null);
        target.Simulation.RestoreNewGameHero(fresh, saved);
        Assert.Equal(kept ? HeldSeed : null, fresh.HeldItem?.ItemSeed);
    }

    private static void Wear(AuthoritativePlayerState player, string worn)
    {
        foreach (var entry in worn.Split(',', StringSplitOptions.RemoveEmptyEntries)) {
            var (slot, kind) = (uint.Parse(entry[..1]), entry[2..]);
            player.Equipment.Add(new(slot, 500 + slot, State(kind)));
        }
    }
}
