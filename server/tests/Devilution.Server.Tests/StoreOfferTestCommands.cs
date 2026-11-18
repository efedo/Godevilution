using Devilution.Protocol.V1;
using Devilution.Server.Stores;
using Devilution.Server.Replay;

namespace Devilution.Server.Tests;

internal static class StoreOfferTestCommands
{
    // Bind before replay, from the fixture's declared initial stock, never from a later replay state.
    internal static ReplayFixture BindFixture(ReplayFixture fixture, StoreCatalog catalog) => fixture with {
        Commands = fixture.Commands.Select(command => command.Kind == "BuyItem"
            ? command with { OfferId = catalog.GetItems(command.StoreId).Single(item => item.StoreSlot == command.StoreSlot).OfferId }
            : command).ToArray(),
    };

    internal static Command Purchase(StoreSimulationExecutor executor, string session, ulong sequence,
        uint storeId, uint slot, ulong requestedTick = 0)
    {
        var snapshot = executor.CreateSnapshot(session, executor.GetPlayerState(session).EntityId,
            executor.GetSessionStateTick(session));
        var offer = snapshot.ActiveStore?.StoreId == storeId
            ? snapshot.ActiveStore.Items.FirstOrDefault(item => item.StoreSlot == slot)?.OfferId ?? string.Empty : string.Empty;
        return new() { ClientSequence = sequence, RequestedTick = requestedTick,
            PurchaseRequested = new() { StoreId = storeId, StoreSlot = slot, OfferId = offer } };
    }
}
