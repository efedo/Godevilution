using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeHealingBeltRefillTests
{
    [Fact]
    public void EmptyBeltWithRecordedSeedOnePotionOffersAnExactManualTransferNotConsumption()
    {
        var scene = Scene(); var player = scene.Players[0]; var source = Reference();
        var hud = new HudPresentation(); hud.SelectHeadlessItem(player, source);
        HudBeltPlacement.Move? submitted = null;
        hud.MoveItemRequested += (item, destination) => submitted = new(item, destination);
        hud.PressHeadlessStoreInBelt();
        Assert.Equal(source, submitted!.Value.Source); Assert.Equal(PlayerItemLocation.Belt, submitted.Value.Destination.Location);
        Assert.Equal(0U, submitted.Value.Destination.Slot); Assert.Null(hud.HeadlessSelectedItem);
        Assert.Single(player.Inventory); Assert.Empty(player.Belt); // Only a normal request; no local ownership/resource mutation.
    }

    [Fact]
    public void TransferEvidenceComparesThePotionByValueAcrossSnapshots()
    {
        var scene = Scene();
        var before = scene.Players.Single();
        var move = NativeHealingBeltRefill.Next(scene, true, false)!.Value;
        var after = before.Clone();
        var potion = after.Inventory.Single();
        after.Inventory.Clear();
        after.Belt.Add(new BeltItemSnapshot { Slot = move.Destination.Slot, ItemSeed = potion.ItemSeed, State = potion.State });

        Assert.NotSame(before.Inventory.Single().State, after.Belt.Single().State);
        Assert.True(NativeHealingBeltRefill.PreservedOnTransfer(before, after, move));
        after.Belt.Single().ItemSeed++;
        Assert.False(NativeHealingBeltRefill.PreservedOnTransfer(before, after, move));
        after.Belt.Single().ItemSeed--;
        after.Belt.Single().State.InventoryWidth++;
        Assert.False(NativeHealingBeltRefill.PreservedOnTransfer(before, after, move));
    }

    [Fact]
    public void RefillUsesTheFirstActuallyEmptySlotAndNeverOverwritesAnotherKindOfItem()
    {
        var scene = Scene(); var player = scene.Players[0];
        player.Belt.Add(new BeltItemSnapshot() { Slot = 0, ItemSeed = 7, State = new() { ItemActionKind = ItemActionKind.RestoreFullMana } });
        Assert.Equal(1U, NativeHealingBeltRefill.Next(scene, true, false)!.Value.Destination.Slot);
        for (uint slot = 1; slot < 8; slot++) player.Belt.Add(new BeltItemSnapshot() { Slot = slot, State = new() });
        Assert.Null(NativeHealingBeltRefill.Next(scene, true, false));
    }

    [Theory]
    [InlineData("pending")] [InlineData("healing")] [InlineData("walking")] [InlineData("hit-recovery")]
    [InlineData("dead")] [InlineData("held")] [InlineData("nearby")]
    [InlineData("wildcard-nearby")] [InlineData("approaching")] [InlineData("missile")]
    public void PreparationNeverRefillsInsteadOfHealingOrFighting(string situation)
    {
        var scene = Scene(); var player = scene.Players[0];
        switch (situation) {
        case "walking": player.NativeWalkPathPending = true; break;
        case "hit-recovery": player.CombatMode = PlayerCombatMode.GotHit; break;
        case "dead": player.Life = 0; break;
        case "held": player.HeldItem = new(); break;
        case "nearby": case "wildcard-nearby": case "approaching":
            scene.Monsters.Add(new MonsterSnapshot() { Alive = true, LevelId = situation == "wildcard-nearby" ? 0U : 12U,
                PositionX = situation == "approaching" ? 40 : 65, PositionY = 35, Moving = situation == "approaching",
                FuturePositionX = 65, FuturePositionY = 35 }); break;
        case "missile": scene.Projectiles.Add(new ProjectileSnapshot() { SourceEntityId = 88, LevelId = 12 }); break;
        }
        Assert.Null(NativeHealingBeltRefill.Next(scene, situation != "pending", situation == "healing"));
    }

    [Fact]
    public void ARefillRechecksThreatsBetweenTransfersAndContinuesUntilTheBeltIsFull()
    {
        var scene = Scene(); var player = scene.Players[0];
        for (var i = 1; i < 10; i++) player.Inventory.Add(player.Inventory[0].Clone());
        for (var transfer = 0; transfer < 8; transfer++) {
            var move = NativeHealingBeltRefill.Next(scene, true, false, continuing: transfer != 0)!.Value;
            var potion = player.Inventory[(int)move.Source.Slot]; player.Inventory.RemoveAt((int)move.Source.Slot);
            player.Belt.Add(new BeltItemSnapshot() { Slot = move.Destination.Slot, ItemSeed = potion.ItemSeed, State = potion.State });
            if (transfer == 2) {
                Assert.Null(NativeHealingBeltRefill.Next(scene, true, false));
                scene.Projectiles.Add(new ProjectileSnapshot() { SourceEntityId = 88, LevelId = 12 });
                Assert.Null(NativeHealingBeltRefill.Next(scene, true, false, continuing: true));
                scene.Projectiles.Clear();
            }
        }
        Assert.Equal(8, player.Belt.Count); Assert.Equal(2, player.Inventory.Count);
        Assert.Null(NativeHealingBeltRefill.Next(scene, true, false, continuing: true));
    }

    [Theory]
    [InlineData("disconnected")] [InlineData("replaced")] [InlineData("large")] [InlineData("non-consumable")]
    public void StaleOrUnavailableManualSelectionsDoNotSubmitAMove(string situation)
    {
        var player = Scene().Players[0]; var hud = new HudPresentation(); hud.SelectHeadlessItem(player, Reference());
        if (situation == "disconnected") hud.HeadlessBeltConnected = false;
        if (situation == "replaced") player.Inventory[0].State.StableItemId++;
        if (situation == "large") player.Inventory[0].State.InventoryHeight = 2;
        if (situation == "non-consumable") player.Inventory[0].State.ItemActionKind = ItemActionKind.Unspecified;
        hud.MoveItemRequested += (_, _) => throw new Exception("Unavailable refill submitted a move");
        hud.PressHeadlessStoreInBelt();
    }

    private static PlayerItemReference Reference() => new() { Location = PlayerItemLocation.Inventory, StableItemId = 2181 };
    private static Snapshot Scene() => new() { Tick = 18353, Players = {
        new PlayerSnapshot { EntityId = 1, LevelId = 12, PositionX = 65, PositionY = 35,
            Life = 15488, LifeMaximum = 15488, CombatMode = PlayerCombatMode.Stand,
            Inventory = { new ItemSnapshot { ItemSeed = 1, State = new() { StableItemId = 2181,
                InventoryWidth = 1, InventoryHeight = 1, ItemActionKind = ItemActionKind.RestoreFullLife } } } } } };
}
