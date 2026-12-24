using Devilution.Diablo;
using Devilution.Domain.Inventory;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** inventory.cpp CheckInvPaste's gold merge and CanBePlacedOnBelt for belt moves, behind replay version 10. */
public sealed class NativeItemMoveRuleTests
{
    private static readonly AuthoritativeCombatRules Rules = new(10, 1, 100);

    private static (DiabloStoreCommandProcessor Processor, AuthoritativePlayerState Player) Create(bool native, params uint[] piles)
        => Create(native, null, piles);

    private static (DiabloStoreCommandProcessor Processor, AuthoritativePlayerState Player) Create(bool native,
        AuthoritativeItemCatalog? items, params uint[] piles)
    {
        var processor = new DiabloStoreCommandProcessor(new StoreCatalog(), combatRules: Rules, items: items) {
            UseNativeItemMoveRules = native,
        };
        var player = new AuthoritativePlayerState(0, 0, 100, 0, 0, new(new(30, 30), new(30, 30), new(30, 30), new(30, 30)), [],
            Enumerable.Repeat(-1, 40).ToArray(), [], 10, 10, 100, 1, 0, 0) { EntityId = 1 };
        for (var i = 0; i < piles.Length; i++) {
            player.Inventory.Add(DiabloGoldInventory.CreateStack((uint)(0x71000001 + i), piles[i], Rules));
            InventoryGridLayout.Fill(player.InventoryGrid, i, i, 1, 1);
        }
        player.Gold = (uint)piles.Sum(pile => pile);
        return (processor, player);
    }

    private static DiabloPlayerItemReference Inv(uint slot) => new(DiabloPlayerItemLocation.Inventory, slot);

    [Fact]
    public void GoldOnGoldMergesIntoThePileUnderTheCursor()
    {
        var (p, player) = Create(true, 100, 200, 300);
        Assert.True(p.Execute(player, new DiabloMoveItemIntent(Inv(0), Inv(2)), 1).Succeeded);
        Assert.Equal(new uint[] { 200, 400 }, player.Inventory.Select(item => item.Price));
        Assert.Equal(400, player.Inventory[1].State.Value);
        Assert.Equal(-1, player.InventoryGrid[0]);
        Assert.Equal(1, player.InventoryGrid[2]);
        Assert.Equal(600U, player.Gold);
    }

    [Fact]
    public void AMergePastMaxGoldFillsThePileAndLeavesTheRestHeld()
    {
        var (p, player) = Create(true, 4000, 3000);
        Assert.True(p.Execute(player, new DiabloMoveItemIntent(Inv(0), Inv(1)), 1).Succeeded);
        Assert.Equal(new uint[] { 2000, 5000 }, player.Inventory.Select(item => item.Price));
        Assert.Equal(0, player.InventoryGrid[0]);
        // A full pile takes nothing; dropping a pile on its own cell is not a merge.
        Assert.Equal(DiabloRuleFailure.NotAllowed, p.Execute(player, new DiabloMoveItemIntent(Inv(0), Inv(1)), 2).Failure);
        Assert.True(p.Execute(player, new DiabloMoveItemIntent(Inv(0), Inv(0)), 3).Succeeded);
        Assert.Equal(new uint[] { 2000, 5000 }, player.Inventory.Select(item => item.Price));
    }

    [Fact]
    public void OlderReplayRulesStillSwapGoldPiles()
    {
        var (p, player) = Create(false, 100, 200);
        Assert.True(p.Execute(player, new DiabloMoveItemIntent(Inv(0), Inv(1)), 1).Succeeded);
        // Both piles stay, exchanged between the two cells.
        Assert.Equal(new uint[] { 200, 100 }, player.InventoryGrid.Take(2).Select(index => player.Inventory[index].Price));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void BeltMovesCheckCanBePlacedOnBeltUnderTheNativeRules(bool native, bool accepted)
    {
        var (p, player) = Create(native, new NativeShrineTestFixture(1, 0, productionItemBindings: true).Items);
        // A 1x1 item the hero cannot use (StatFlag false) is refused by CanBePlacedOnBelt.
        var ring = AuthoritativeItemState.Empty with { ItemType = 12, StableItemId = 9, InventoryWidth = 1, InventoryHeight = 1 };
        player.Inventory.Add(new(0, 0, 0x72000001, 0, 0, ring));
        InventoryGridLayout.Fill(player.InventoryGrid, 0, 0, 1, 1);
        var result = p.Execute(player, new DiabloMoveItemIntent(Inv(0), new(DiabloPlayerItemLocation.Belt, 3)), 1);
        Assert.Equal(accepted, result.Succeeded);
        Assert.Equal(accepted ? 1 : 0, player.Belt.Count);

        var usable = ring with { StatFlag = true, StableItemId = 10 };
        player.Inventory.Add(new(0, 0, 0x72000002, 0, 0, usable));
        InventoryGridLayout.Fill(player.InventoryGrid, 5, player.Inventory.Count - 1, 1, 1);
        Assert.True(p.Execute(player, new DiabloMoveItemIntent(Inv((uint)player.Inventory.Count - 1),
            new(DiabloPlayerItemLocation.Belt, 4)), 2).Succeeded);
    }
}
