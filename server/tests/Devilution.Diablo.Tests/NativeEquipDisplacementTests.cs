using Devilution.Diablo;
using Devilution.Domain.Inventory;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/**
 * inventory.cpp ChangeTwoHandItem with the weapon lifted from a hand, and ChangeEquippedItem from the belt or stash:
 * displaced items are planned into the inventory first, so a refusal changes nothing and a success keeps every item.
 */
public sealed class NativeEquipDisplacementTests
{
    private static readonly AuthoritativeCombatRules Rules = new(10, 1, 100);
    private static readonly Lazy<AuthoritativeItemCatalog> Catalog =
        new(() => new NativeShrineTestFixture(1, 0, productionItemBindings: true).Items);
    private const uint Head = 0, RingLeft = 1, Left = 4, Right = 5;
    private static uint nextSeed = 0x73000001;

    private static AuthoritativeItemState Item(Func<AuthoritativeItemDefinition, bool> match)
    {
        var items = Catalog.Value;
        var definition = items.Definitions.First(definition => definition.ItemId != 0 && match(definition));
        return items.Generate(definition.ItemId, nextSeed++) with { StatFlag = true, Deleted = false };
    }

    private static bool Kind(AuthoritativeItemDefinition definition, DiabloEquipmentSlotKind kind)
        => AuthoritativeItemClassification.GetEquipmentSlotKind(definition) == kind;

    private static AuthoritativeItemState TwoHander() => Item(d => Kind(d, DiabloEquipmentSlotKind.TwoHanded));
    private static AuthoritativeItemState Sword() => Item(d => Kind(d, DiabloEquipmentSlotKind.Hand) && AuthoritativeItemClassification.IsWeapon(d)
        && d.InventoryWidth == 1 && d.InventoryHeight == 3);
    private static AuthoritativeItemState Shield() => Item(d => Kind(d, DiabloEquipmentSlotKind.Hand) && !AuthoritativeItemClassification.IsWeapon(d)
        && d.InventoryWidth == 2 && d.InventoryHeight is 2 or 3);
    private static AuthoritativeItemState Helm() => Item(d => Kind(d, DiabloEquipmentSlotKind.Helmet));
    private static AuthoritativeItemState Ring() => Item(d => Kind(d, DiabloEquipmentSlotKind.Ring));

    private static (DiabloStoreCommandProcessor Processor, AuthoritativePlayerState Player) Create(bool native = true)
    {
        var processor = new DiabloStoreCommandProcessor(new StoreCatalog(), combatRules: Rules, items: Catalog.Value) {
            UseNativeItemMoveRules = native,
        };
        var player = new AuthoritativePlayerState(0, 0, 100, 0, 0, new(new(250, 250), new(250, 250), new(250, 250), new(250, 250)), [],
            Enumerable.Repeat(-1, 40).ToArray(), [], 10, 10, 100, 1, 0, 0) { EntityId = 1 };
        return (processor, player);
    }

    private static void Equip(AuthoritativePlayerState player, uint slot, AuthoritativeItemState state)
        => player.Equipment.Add(new(slot, nextSeed++, state));

    /** Fills the inventory with 1x1 gold, leaving the cells for which free returns true. */
    private static void FillInventory(AuthoritativePlayerState player, Func<int, int, bool>? free = null)
    {
        for (var cell = 0; cell < 40; cell++) {
            if (free?.Invoke(cell % 10, cell / 10) == true) continue;
            player.Inventory.Add(DiabloGoldInventory.CreateStack(nextSeed++, 100, Rules));
            InventoryGridLayout.Fill(player.InventoryGrid, cell, player.Inventory.Count - 1, 1, 1);
        }
    }

    private static string Snapshot(AuthoritativePlayerState player) => string.Join("|",
        string.Join(",", player.Inventory.Select(item => item.ItemSeed)), string.Join(",", player.InventoryGrid),
        string.Join(",", player.Equipment.OrderBy(item => item.Slot).Select(item => $"{item.Slot}:{item.ItemSeed}")),
        string.Join(",", player.Belt.Select(item => $"{item.Slot}:{item.ItemSeed}")),
        string.Join(",", player.Stash.Select(item => $"{item.Page}/{item.Cell}:{item.ItemSeed}")));

    private static int Count(AuthoritativePlayerState player)
        => player.Inventory.Count + player.Equipment.Count + player.Belt.Count + player.Stash.Count;

    private static uint SeedAt(AuthoritativePlayerState player, uint slot) => player.Equipment.Single(item => item.Slot == slot).ItemSeed;

    private static DiabloAutoEquipItemIntent Equipping(DiabloPlayerItemLocation location, uint slot, uint target, uint page = 0)
        => new(new(location, slot, 0, page), target);

    private static void AssertRefused(DiabloStoreCommandProcessor p, AuthoritativePlayerState player, DiabloStoreIntent intent,
        DiabloRuleFailure failure)
    {
        var before = Snapshot(player);
        Assert.Equal(failure, p.Execute(player, intent, 1).Failure);
        Assert.Equal(before, Snapshot(player));
    }

    private static void AssertMoved(DiabloStoreCommandProcessor p, AuthoritativePlayerState player, DiabloStoreIntent intent)
    {
        var count = Count(player);
        Assert.True(p.Execute(player, intent, 1).Succeeded);
        Assert.Equal(count, Count(player));
    }

    [Fact]
    public void ATwoHanderInTheRightHandMovesLeftAndDisplacesTheLeftHand()
    {
        var (p, player) = Create();
        Equip(player, Right, TwoHander());
        Equip(player, Left, Sword());
        var weapon = SeedAt(player, Right);
        var sword = SeedAt(player, Left);
        AssertMoved(p, player, Equipping(DiabloPlayerItemLocation.Equipment, Right, Left));
        Assert.Equal(weapon, SeedAt(player, Left));
        Assert.DoesNotContain(player.Equipment, item => item.Slot == Right);
        Assert.Equal(sword, Assert.Single(player.Inventory).ItemSeed);
    }

    [Fact]
    public void ATwoHanderBesideAShieldDisplacesTheShieldOrIsRefusedWhenTheInventoryIsFull()
    {
        var (p, player) = Create();
        Equip(player, Left, TwoHander());
        Equip(player, Right, Shield());
        FillInventory(player);
        AssertRefused(p, player, Equipping(DiabloPlayerItemLocation.Equipment, Left, Right), DiabloRuleFailure.NotAllowed);

        var (q, roomy) = Create();
        Equip(roomy, Left, TwoHander());
        Equip(roomy, Right, Shield());
        var shield = SeedAt(roomy, Right);
        AssertMoved(q, roomy, Equipping(DiabloPlayerItemLocation.Equipment, Left, Right));
        Assert.Equal(shield, Assert.Single(roomy.Inventory).ItemSeed);
        // Alone in the left hand it is already where ChangeTwoHandItem puts it.
        var before = Snapshot(roomy);
        Assert.True(q.Execute(roomy, Equipping(DiabloPlayerItemLocation.Equipment, Left, Left), 2).Succeeded);
        Assert.Equal(before, Snapshot(roomy));
    }

    [Fact]
    public void OnlyTwoHandersEquipFromAHandAndOnlyOntoTheHands()
    {
        var (p, player) = Create();
        Equip(player, Left, Sword());
        Equip(player, Head, Helm());
        AssertRefused(p, player, Equipping(DiabloPlayerItemLocation.Equipment, Left, Right), DiabloRuleFailure.InvalidTarget);
        AssertRefused(p, player, Equipping(DiabloPlayerItemLocation.Equipment, Head, Head), DiabloRuleFailure.InvalidTarget);
        var (q, two) = Create();
        Equip(two, Left, TwoHander());
        AssertRefused(q, two, Equipping(DiabloPlayerItemLocation.Equipment, Left, Head), DiabloRuleFailure.InvalidTarget);
    }

    [Fact]
    public void AStashHelmTakesAnOccupiedHeadAndTheOldHelmGoesToTheInventory()
    {
        var (p, player) = Create();
        Equip(player, Head, Helm());
        var old = SeedAt(player, Head);
        var helm = Helm();
        player.Stash.Add(new(0, 0, 0, 0, nextSeed++, 0, 0, helm));
        var seed = player.Stash[0].ItemSeed;
        AssertRefused(p, player, Equipping(DiabloPlayerItemLocation.Stash, 0, Head), DiabloRuleFailure.NotAllowed);
        player.StashOpen = true;
        AssertMoved(p, player, Equipping(DiabloPlayerItemLocation.Stash, 0, Head));
        Assert.Equal(seed, SeedAt(player, Head));
        Assert.Empty(player.Stash);
        Assert.Equal(old, Assert.Single(player.Inventory).ItemSeed);
    }

    [Fact]
    public void AStashTwoHanderDisplacesBothHandsOnlyWhenBothFit()
    {
        var (p, player) = Create();
        Equip(player, Left, Sword());
        Equip(player, Right, Shield());
        player.Stash.Add(new(0, 0, 0, 0, nextSeed++, 0, 0, TwoHander()));
        player.StashOpen = true;
        // Room for one hand item only: the sword (1x3) or the shield fits the free 2x3 corner, not both.
        FillInventory(player, (x, y) => x < 2 && y < 3);
        AssertRefused(p, player, Equipping(DiabloPlayerItemLocation.Stash, 0, Left), DiabloRuleFailure.NotAllowed);

        player.Inventory.Clear();
        player.Gold = 0; // The wallet follows the cleared gold piles.
        player.InventoryGrid.Clear();
        player.InventoryGrid.AddRange(Enumerable.Repeat(-1, 40));
        AssertMoved(p, player, Equipping(DiabloPlayerItemLocation.Stash, 0, Left));
        Assert.Single(player.Equipment);
        Assert.Equal(2, player.Inventory.Count);
        Assert.Empty(player.Stash);
    }

    [Fact]
    public void ABeltRingTakesAnOccupiedRingSlot()
    {
        var (p, player) = Create();
        Equip(player, RingLeft, Ring());
        var old = SeedAt(player, RingLeft);
        player.Belt.Add(new(3, nextSeed++, Ring()));
        var seed = player.Belt[0].ItemSeed;
        AssertMoved(p, player, Equipping(DiabloPlayerItemLocation.Belt, 3, RingLeft));
        Assert.Equal(seed, SeedAt(player, RingLeft));
        Assert.Empty(player.Belt);
        Assert.Equal(old, Assert.Single(player.Inventory).ItemSeed);
    }

    [Fact]
    public void UnusableItemsFullInventoriesAndOlderReplayRulesChangeNothing()
    {
        var (p, player) = Create();
        Equip(player, RingLeft, Ring());
        player.Belt.Add(new(3, nextSeed++, Ring() with { StatFlag = false }));
        AssertRefused(p, player, Equipping(DiabloPlayerItemLocation.Belt, 3, RingLeft), DiabloRuleFailure.InvalidTarget);
        player.Belt[0] = player.Belt[0] with { State = player.Belt[0].State with { StatFlag = true } };
        FillInventory(player);
        AssertRefused(p, player, Equipping(DiabloPlayerItemLocation.Belt, 3, RingLeft), DiabloRuleFailure.NotAllowed);

        var (old, legacy) = Create(native: false);
        Equip(legacy, RingLeft, Ring());
        legacy.Belt.Add(new(3, nextSeed++, Ring()));
        AssertRefused(old, legacy, Equipping(DiabloPlayerItemLocation.Belt, 3, RingLeft), DiabloRuleFailure.InvalidTarget);
        Equip(legacy, Right, TwoHander());
        AssertRefused(old, legacy, Equipping(DiabloPlayerItemLocation.Equipment, Right, Left), DiabloRuleFailure.InvalidTarget);
    }
}
