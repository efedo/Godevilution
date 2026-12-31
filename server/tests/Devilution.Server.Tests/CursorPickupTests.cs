using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

/** PickupWorldItemRequested.to_cursor and PLAYER_ITEM_LOCATION_HELD across the wire, saves and hero archives. */
public sealed class CursorPickupTests
{
    private const string Session = "cursor";
    private const uint PlayerId = 0x70000001, ItemEntityId = 0x4000A000, ItemSeed = 145;
    private const AuthoritativeProtocolFeatures Features = AuthoritativeProtocolFeatures.CursorPickup
        | AuthoritativeProtocolFeatures.CommitBoundaryCommandSnapshots;

    private static StoreSimulationExecutor Activate(AuthoritativeProtocolFeatures features, out DiabloWorldState world, bool item = true,
        bool participant = true)
    {
        var activation = CavesRunTestFixture.Activate(legacy: true);
        world = activation.Simulation.WorldState;
        var template = activation.PlayerLoadouts.CreateTemplate(Session, 0, null, null, null, 0, 75, 68);
        var executor = new StoreSimulationExecutor(activation, (_, _) => template, null, features);
        if (participant) executor.InitializeParticipant(Session, new AuthoritativeParticipantSelection(null) { EntityId = PlayerId });
        if (item) {
            var items = activation.Simulation.Items!;
            var state = items.Generate(items.Definitions.First(row => row.NativeItemIndex == 24).ItemId, ItemSeed);
            var hero = executor.GetPlayerState(Session);
            world.AddWorldItem(new AuthoritativeWorldItem(ItemEntityId, hero.LevelId, hero.PositionX - 1, hero.PositionY, ItemSeed, (uint)state.Value, state));
        }
        return executor;
    }

    private static Command Pickup(ulong sequence) => new() {
        ClientSequence = sequence, RequestedTick = 1, PickupWorldItemRequested = new() { ItemEntityId = ItemEntityId, ToCursor = true },
    };

    private static Command Place(ulong sequence, uint cell) => new() {
        ClientSequence = sequence, RequestedTick = 1, MoveItemRequested = new() {
            Item = new() { Location = PlayerItemLocation.Held },
            Destination = new() { Location = PlayerItemLocation.Inventory, Slot = cell },
        },
    };

    private static int Copies(StoreSimulationExecutor executor)
    {
        var player = executor.GetPlayerState(Session);
        return player.Inventory.Count(item => item.ItemSeed == ItemSeed) + player.Belt.Count(item => item.ItemSeed == ItemSeed)
            + (player.HeldItem?.ItemSeed == ItemSeed ? 1 : 0) + executor.CreateSnapshot(Session, PlayerId, 1).WorldItems.Count(item => item.ItemSeed == ItemSeed);
    }

    [Fact]
    public void AHeldItemSurvivesACrashAtEveryStepAndRetriesDoNotRepeatIt()
    {
        var executor = Activate(Features, out _);
        var commands = new AuthoritativeCommandServer(executor);
        var beforePickup = (Module: executor.CaptureCohortState(), Ledger: commands.CaptureCohortState());
        var picked = commands.Process(Session, Pickup(1), 1);
        Assert.True(picked.Status == CommandStatus.Accepted, picked.RejectReason.ToString());
        Assert.Equal(CommandStatus.Duplicate, commands.Process(Session, Pickup(1), 1).Status);
        Assert.Equal(1, Copies(executor));
        var wire = executor.CreateSnapshot(Session, PlayerId, 1);
        Assert.Equal(ItemSeed, wire.Players[0].HeldItem.ItemSeed);
        Assert.Empty(wire.WorldItems.Where(item => item.EntityId == ItemEntityId));
        AuthoritativeSnapshotValidator.Validate(wire);
        var held = (Module: executor.CaptureCohortState(), Ledger: commands.CaptureCohortState());

        // The host died before its next checkpoint: the item is back on the floor and the retried pickup takes it once.
        (executor, commands) = Restart(beforePickup);
        Assert.Equal(1, Copies(executor));
        Assert.Null(executor.GetPlayerState(Session).HeldItem);
        Assert.Equal(CommandStatus.Accepted, commands.Process(Session, Pickup(1), 1).Status);
        Assert.Equal(1, Copies(executor));

        // The checkpoint has the held item: a retry is a duplicate, and the placement works after the restart.
        (executor, commands) = Restart(held);
        Assert.Equal(ItemSeed, executor.GetPlayerState(Session).HeldItem!.ItemSeed);
        Assert.Equal(CommandStatus.Duplicate, commands.Process(Session, Pickup(1), 1).Status);
        Assert.Equal(CommandStatus.Accepted, commands.Process(Session, Place(2, 33), 1).Status);
        Assert.Equal(CommandStatus.Duplicate, commands.Process(Session, Place(2, 33), 1).Status);
        Assert.Equal(CommandRejectReason.InvalidTarget, commands.Process(Session, Place(3, 34), 1).RejectReason);
        Assert.Null(executor.GetPlayerState(Session).HeldItem);
        Assert.Equal(1, Copies(executor));
    }

    private static (StoreSimulationExecutor, AuthoritativeCommandServer) Restart(
        (AuthoritativeModuleCohortState Module, AuthoritativeCommandCohortState Ledger) saved)
    {
        var fresh = Activate(Features, out _, item: false, participant: false);
        using (var prepared = fresh.PrepareCohortRestore(saved.Module)) fresh.CommitCohortRestore(prepared);
        Assert.Equal(saved.Module.SerializedState, fresh.CaptureCohortState().SerializedState);
        var commands = new AuthoritativeCommandServer(fresh);
        commands.InitializeCohortState(saved.Ledger);
        return (fresh, commands);
    }

    [Fact]
    public void OnlyMovesAndEquipsMayNameTheHeldItem()
    {
        var executor = Activate(Features, out _);
        Assert.True(executor.Execute(Session, Pickup(1), 1).Succeeded);
        var held = new PlayerItemReference { Location = PlayerItemLocation.Held };
        var cell = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 3 };
        foreach (var command in new[] {
            new Command { SellItemRequested = new() { Item = held } },
            new Command { UseConsumableRequested = new() { Item = held } },
            new Command { DropItemRequested = new() { Item = held, TargetX = 74, TargetY = 68 } },
            new Command { MoveItemRequested = new() { Item = cell, Destination = held } },
            new Command { MoveItemRequested = new() { Item = new() { Location = PlayerItemLocation.Held, Slot = 1 }, Destination = cell } },
        })
            Assert.Equal(CommandRejectReason.Malformed, executor.Execute(Session, command, 1).RejectReason);
        Assert.Equal(1, Copies(executor));
        Assert.NotNull(executor.GetPlayerState(Session).HeldItem);
    }

    [Fact]
    public void AHostWithoutTheFeatureRefusesTheNewFields()
    {
        var executor = Activate(AuthoritativeProtocolFeatures.None, out var world);
        Assert.Equal(CommandRejectReason.NotAllowed, executor.Execute(Session, Pickup(1), 1).RejectReason);
        Assert.Equal(CommandRejectReason.NotAllowed, executor.Execute(Session, Place(2, 0), 1).RejectReason);
        Assert.True(world.WorldItems.ContainsKey(ItemEntityId));
        Assert.True(executor.Execute(Session, new Command { PickupWorldItemRequested = new() { ItemEntityId = ItemEntityId } }, 1).Succeeded);
        Assert.Null(executor.GetPlayerState(Session).HeldItem);
    }

    [Fact]
    public void APackedHeroCarriesItsHeldItemIntoTheNextGame()
    {
        var executor = Activate(Features, out _);
        Assert.True(executor.Execute(Session, Pickup(1), 1).Succeeded);
        var packed = executor.PackMenuHero(Session);
        var next = Activate(Features, out _, item: false);
        next.RefreshMenuHero(Session, new AuthoritativeMenuHero(Session, next.CohortModuleId, packed.SerializedPlayer) { PackedPlayer = true });
        Assert.Equal(ItemSeed, next.GetPlayerState(Session).HeldItem!.ItemSeed);
        Assert.True(next.Execute(Session, Place(1, 33), 1).Succeeded);
    }
}
