using Devilution.Protocol.V1;
using Devilution.Server.Stores;

namespace Devilution.Server.Tests;

internal static class StoreOfferTestCommands
{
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
