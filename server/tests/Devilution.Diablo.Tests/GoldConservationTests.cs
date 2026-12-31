using Devilution.Domain.Inventory;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Native has one gold total, the sum of the backpack piles (inventory.cpp CalculateGold). */
public sealed class GoldConservationTests
{
    private const uint LevelId = 5;

    private sealed class Session
    {
        public Session(params uint[] piles)
        {
            Fixture = new NativeShrineTestFixture((int)LevelId, 0, productionItemBindings: true);
            Rules = Fixture.Simulation.CombatRules;
            Items = Fixture.Items;
            var shop = new StoreCatalog();
            Goods = Items.Generate(Items.Definitions.First(item => item.NativeItemIndex == 24).ItemId, 145) with { StatFlag = true };
            shop.AddStore(1, Enumerable.Range(0, 1000).Select(slot => new StoreItem((uint)slot, (uint)slot + 5000, 50) { State = Goods }));
            Store = new DiabloStoreCommandProcessor(shop, combatRules: Rules, items: Items,
                random: new DeterministicLegacyRandom(77));
            Combat = new DiabloCombatCommandProcessor(Fixture.World, Fixture.Spells, Rules, new DeterministicLegacyRandom(78),
                playerClasses: Fixture.Classes, items: Items);
            var stat = new PlayerAttributeState(50, 50);
            Hero = new AuthoritativePlayerState(0, 0, 6000, 0, 0, new(stat, stat, stat, stat), [],
                Enumerable.Repeat(-1, 40).ToArray(), [], 50, 51, 6400, 1, LevelId, 0, items: Items) { EntityId = 1, StashOpen = true };
            for (var index = 0; index < piles.Length; index++) AddPile(piles[index], index);
            Hero.Gold = (uint)piles.Sum(pile => pile);
        }

        public NativeShrineTestFixture Fixture { get; }
        public AuthoritativeCombatRules Rules { get; }
        public AuthoritativeItemCatalog Items { get; }
        public DiabloStoreCommandProcessor Store { get; }
        public AuthoritativeItemState Goods { get; }
        public DiabloCombatCommandProcessor Combat { get; }
        public AuthoritativePlayerState Hero { get; }
        public uint Maximum => (uint)Rules.DeathGoldMaximumStack;

        public bool IsGold(AuthoritativeItemState state) => DiabloGoldInventory.HasGoldIdentity(state, Rules, Items);
        public long Piles => Hero.Inventory.Where(item => IsGold(item.State)).Sum(item => (long)item.Price);
        public long Held => Hero.HeldItem is { } held && IsGold(held.State) ? held.Price : 0;
        public long Floor => Fixture.World.WorldItems.Values.Where(item => IsGold(item.State)).Sum(item => (long)item.Price);
        public long Total => Piles + Held + Hero.StashGold + Floor;

        public void AddPile(uint value, int cell)
        {
            InventoryGridLayout.Fill(Hero.InventoryGrid, cell, Hero.Inventory.Count, 1, 1);
            Hero.Inventory.Add(DiabloGoldInventory.CreateStack((uint)(0x71000001 + cell), value, Rules, Items));
        }

        public DiabloIntentResult Do(DiabloStoreIntent intent) => Store.Execute(Hero, intent, 1);
        public DiabloIntentResult Trade(DiabloStoreIntent intent)
        {
            (Hero.StashOpen, Hero.ActiveStoreId) = (false, 1);
            var result = Do(intent);
            (Hero.StashOpen, Hero.ActiveStoreId) = (true, null);
            return result;
        }

        public DiabloWorldIntentResult Do(DiabloWorldIntent intent) => Fixture.Rules.Execute(Hero, intent, 1, [Hero]);

        public void Replay(uint version)
        {
            Fixture.Rules.SoundRandomReplayVersion = version;
            Combat.SoundRandomReplayVersion = version;
            Store.KeepsGoldInPiles = version >= DiabloSimulation.NativeAutoGetItemReplayVersion;
        }

        /** Another player's killing blow; only gold drops, because the nameless hero leaves no ear. */
        public void Kill()
        {
            var stat = new PlayerAttributeState(250, 250);
            var killer = new AuthoritativePlayerState(0, 0, 6400, 0, 0, new(stat, stat, stat, stat), [], Enumerable.Repeat(-1, 40).ToArray(), [],
                Hero.PositionX, Hero.PositionY + 1, 6400, 50, LevelId, 0) { EntityId = 2, FriendlyMode = false };
            killer.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
                ItemType = 1, ItemClass = 1, MinDamage = 200, MaxDamage = 200, StatFlag = true,
            }));
            for (var blow = 0; blow < 100 && Hero.Life > 0; blow++)
                Combat.Execute(killer, new DiabloAttackIntent(Hero.EntityId), ++tick, [killer, Hero]);
            Assert.Equal(0, Hero.Life);
        }

        private ulong tick;

        public (int X, int Y) FreeTile()
        {
            for (var y = -1; y <= 1; y++)
                for (var x = -1; x <= 1; x++)
                    if ((x, y) != (0, 0) && Fixture.World.CanPutNativeItem(LevelId, Hero.PositionX + x, Hero.PositionY + y))
                        return (Hero.PositionX + x, Hero.PositionY + y);
            return (Hero.PositionX, Hero.PositionY - 9); // Refused as too far away.
        }

        public void RequireAgreement(long total)
        {
            Assert.Equal(Piles, (long)Hero.Gold);
            Assert.Equal(total, Total);
            for (var index = 0; index < Hero.Inventory.Count; index++)
                Assert.True(InventoryGridLayout.FindAnchor(Hero.InventoryGrid, index) >= 0);
            Assert.Equal(Hero.Inventory.Count, Hero.InventoryGrid.Where(cell => cell >= 0).Distinct().Count());
        }
    }

    private static DiabloPlayerItemReference Pack(int index) => new(DiabloPlayerItemLocation.Inventory, (uint)index);

    /** The reviewer's case: a dropped pile must not still be in the wallet. */
    [Fact]
    public void ADroppedPileCannotBeDeposited()
    {
        var session = new Session(1000);
        var (x, y) = session.FreeTile();
        Assert.True(session.Do(new DiabloDropItemIntent(Pack(0), x, y)).Succeeded);
        session.RequireAgreement(1000);
        Assert.Equal(DiabloRuleFailure.InsufficientResources, session.Do(new DiabloDepositStashGoldIntent(1000)).Failure);
        Assert.Equal((0U, 0U, 1000L), (session.Hero.Gold, session.Hero.StashGold, session.Floor));
    }

    [Fact]
    public void DepositsTakePilesAndWithdrawalsMakeThem()
    {
        var session = new Session(300, 5000, 700);
        Assert.True(session.Do(new DiabloDepositStashGoldIntent(700)).Succeeded);
        // The pile of exactly that size is the one the Classic cursor holds.
        Assert.Equal([300U, 5000U], session.Hero.Inventory.Select(item => item.Price));
        Assert.True(session.Do(new DiabloDepositStashGoldIntent(400)).Succeeded);
        Assert.Equal([4900U], session.Hero.Inventory.Select(item => item.Price));
        Assert.True(session.Do(new DiabloWithdrawStashGoldIntent(1100)).Succeeded);
        Assert.Equal([5000U, 1000U], session.Hero.Inventory.Select(item => item.Price));
        session.RequireAgreement(6000);
        Assert.Equal(0U, session.Hero.StashGold);
    }

    [Fact]
    public void AWithdrawalWithoutRoomIsRefused()
    {
        var session = new Session(Enumerable.Repeat(5000U, 39).ToArray());
        session.Hero.StashGold = 6000;
        Assert.Equal(DiabloRuleFailure.NotAllowed, session.Do(new DiabloWithdrawStashGoldIntent(5001)).Failure);
        Assert.True(session.Do(new DiabloWithdrawStashGoldIntent(5000)).Succeeded);
        session.RequireAgreement(39 * 5000 + 6000);
    }

    [Theory]
    [InlineData(1001U, 13U, true)]
    [InlineData(1001U, 12U, false)]
    public void HalvingAnOddTotalOnDeathLeavesTheWalletOnThePiles(uint gold, uint version, bool agrees)
    {
        var session = new Session(gold);
        session.Replay(version);
        session.Hero.StashGold = 9;
        session.Kill();
        Assert.Equal(0, session.Hero.Life);
        Assert.Equal((501L, 500L), (session.Piles, session.Floor));
        Assert.Equal(agrees ? 501U : 500U, session.Hero.Gold);
    }

    /** A second death after an odd one made new gold from the wallet while the piles stayed. */
    [Fact]
    public void RepeatedDeathsConserveGold()
    {
        var session = new Session(1001, 333, 5000);
        for (var death = 0; death < 4; death++) {
            session.Kill();
            session.RequireAgreement(6334);
            session.Hero.Life = 6000;
            session.Hero.CombatMode = DiabloPlayerCombatMode.Stand;
        }
    }

    /**
     * A save from an older host: the larger of the two amounts stays, so nothing disappears. Piles that the wallet missed
     * count again, and wallet gold without piles becomes piles, then stash gold.
     */
    [Theory]
    [InlineData(400U, 1000U, 1000U, 0U)] // Deposited without losing the piles.
    [InlineData(2500U, 1000U, 2500U, 0U)] // Withdrawn without gaining piles.
    [InlineData(700U, 0U, 700U, 0U)]
    [InlineData(300_000U, 1000U, 200_000U, 100_000U)] // More than the backpack holds.
    public void AnOlderSavesMismatchIsSettledOnceByTheFirstOperation(uint wallet, uint pile, uint expected, uint stash)
    {
        var session = new Session(pile == 0 ? [] : [pile]);
        session.Hero.Gold = wallet;
        Assert.True(session.Do(new DiabloCloseStashIntent()).Succeeded);
        Assert.Equal((expected, stash), (session.Hero.Gold, session.Hero.StashGold));
        session.RequireAgreement(expected + stash);
        Assert.True(session.Do(new DiabloOpenStashIntent()).Succeeded);
        session.RequireAgreement(expected + stash);
    }

    [Fact]
    public void OlderCommandLogsKeepTheRecordedWallet()
    {
        var session = new Session(1000);
        session.Replay(12);
        var (x, y) = session.FreeTile();
        Assert.True(session.Do(new DiabloDropItemIntent(Pack(0), x, y)).Succeeded);
        Assert.True(session.Do(new DiabloDepositStashGoldIntent(1000)).Succeeded);
        Assert.True(session.Do(new DiabloWithdrawStashGoldIntent(400)).Succeeded);
        Assert.Equal((400U, 600U, 0L), (session.Hero.Gold, session.Hero.StashGold, session.Piles));
    }

    /** Authored content without native gold keeps a wallet that no pile backs. */
    [Fact]
    public void AnAuthoredWalletWithoutPilesStillWorks()
    {
        var rules = new AuthoritativeCombatRules(10, 1, 100);
        var store = new DiabloStoreCommandProcessor(new StoreCatalog(), combatRules: rules);
        var stat = new PlayerAttributeState(50, 50);
        var hero = new AuthoritativePlayerState(100, 0, 6000, 0, 0, new(stat, stat, stat, stat), [],
            Enumerable.Repeat(-1, 40).ToArray(), [], 1, 1, 6400, 1, 0, 0) { EntityId = 1, StashOpen = true };
        Assert.True(store.Execute(hero, new DiabloDepositStashGoldIntent(75), 1).Succeeded);
        Assert.True(store.Execute(hero, new DiabloWithdrawStashGoldIntent(20), 1).Succeeded);
        Assert.Equal((45U, 55U, 0), (hero.Gold, hero.StashGold, hero.Inventory.Count));
        // Its piles, where it has them, still follow the wallet.
        hero.Inventory.Add(DiabloGoldInventory.CreateStack(9, 45, rules));
        hero.InventoryGrid[0] = 0;
        hero.Gold = 45;
        Assert.True(store.Execute(hero, new DiabloDepositStashGoldIntent(45), 1).Succeeded);
        Assert.Empty(hero.Inventory);
        Assert.True(store.Execute(hero, new DiabloWithdrawStashGoldIntent(30), 1).Succeeded);
        Assert.Equal((30U, 30L), (hero.Gold, hero.Inventory.Sum(item => (long)item.Price)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomGoldOperationsConserveTheTotal(int seed)
    {
        var random = new Random(seed);
        var session = new Session(5000, 5000, 1234, 1, 777, 5000);
        var hero = session.Hero;
        hero.StashGold = 20_001;
        for (var index = 0; index < 4; index++) {
            InventoryGridLayout.Fill(hero.InventoryGrid, 20 + index, hero.Inventory.Count, 1, 1);
            hero.Inventory.Add(new(0, 0, (uint)index + 300, 1, 0, session.Goods));
        }
        // Carried, held, stashed and dropped gold, less what the shop was paid and plus what it paid.
        var total = session.Total;
        var shopRules = new DiabloStoreRules();
        uint offer = 0;
        var accepted = new int[14];
        uint Amount() => (uint)(random.Next(4) switch { 0 => random.Next(1, 20), 1 => random.Next(1, 7000), 2 => (int)hero.Gold, _ => 5000 });
        DiabloPlayerItemReference AnyItem() => Pack(random.Next(Math.Max(1, hero.Inventory.Count)));
        for (var step = 0; step < 3000; step++) {
            var action = random.Next(accepted.Length);
            var held = new DiabloPlayerItemReference(DiabloPlayerItemLocation.Held, 0);
            var floor = session.Fixture.World.WorldItems.Values.OrderBy(_ => random.Next()).FirstOrDefault();
            if (floor is not null && action is 3 or 4) (hero.PositionX, hero.PositionY) = (floor.PositionX, floor.PositionY);
            var succeeded = action switch {
                0 => session.Do(new DiabloDepositStashGoldIntent(Amount())).Succeeded,
                1 => session.Do(new DiabloWithdrawStashGoldIntent(Amount())).Succeeded,
                2 => session.Do(new DiabloSplitGoldIntent(AnyItem(), Amount())).Succeeded,
                3 or 4 => floor is not null && session.Do(new DiabloPickupWorldItemIntent(floor.EntityId, ToCursor: action == 4)).Succeeded,
                5 => session.FreeTile() is var (x, y) && session.Do(new DiabloDropItemIntent(AnyItem(), x, y)).Succeeded,
                6 => session.FreeTile() is var (x, y) && session.Do(new DiabloDropHeldItemIntent(x, y)).Succeeded,
                7 => session.Do(new DiabloMoveItemIntent(held, Pack(random.Next(40)))).Succeeded,
                8 => session.Do(new DiabloMoveItemIntent(held, new(DiabloPlayerItemLocation.Stash, 0))).Succeeded,
                9 => session.Do(new DiabloMoveItemIntent(AnyItem(), Pack(random.Next(40)))).Succeeded,
                10 => session.Do(new DiabloSortInventoryIntent()).Succeeded,
                12 => Buy(),
                13 => Sell(),
                _ => random.Next(20) == 0 && Die(),
            };
            if (succeeded) accepted[action]++;
            session.RequireAgreement(total);
        }
        Assert.All(accepted, count => Assert.NotEqual(0, count));

        bool Buy()
        {
            if (!session.Trade(new DiabloPurchaseIntent(1, offer)).Succeeded) return false;
            offer++;
            total -= 50;
            return true;
        }

        bool Sell()
        {
            var item = AnyItem();
            if (item.Slot >= hero.Inventory.Count) return false;
            var price = shopRules.GetSalePrice(hero.Inventory[(int)item.Slot]);
            if (!session.Trade(new DiabloSellItemIntent(item, item.Slot)).Succeeded) return false;
            total += price;
            return true;
        }

        bool Die()
        {
            session.Kill();
            session.RequireAgreement(total);
            hero.Life = 6000;
            hero.CombatMode = DiabloPlayerCombatMode.Stand;
            return true;
        }
    }
}
