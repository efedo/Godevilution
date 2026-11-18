namespace Devilution.Diablo;

public sealed partial class StoreCatalog
{
    // Runtime-only leases belong to the existing stock. They never enter saves or hashes.
    internal sealed class Session
    {
        internal bool IsCurrent { get; private set; } = true;
        internal void Invalidate() => IsCurrent = false;
    }

    private sealed class StoreStock : Dictionary<uint, StoreItem>
    {
        internal Session Session { get; private set; } = new();
        internal void InvalidateSessions()
        {
            Session.Invalidate();
            Session = new();
        }
    }

    private sealed record PersonalStock(DiabloPersonalStoreState State)
    {
        internal Session Session { get; } = new();
    }

    internal Session? CaptureSession(uint storeId, uint playerId)
        => personalStocks.TryGetValue((storeId, playerId), out var personal) ? personal.Session
            : stores.TryGetValue(storeId, out var stock) ? stock.Session : null;
}
