using Devilution.Protocol.V1;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    private static void RequireStorePurchaseQuotes(CommandBatch batch)
    {
        foreach (var command in batch.Commands) {
            if (command.PurchaseRequested is { HasOfferId: false } purchase) {
                // Preserve the missing-required-quote refusal in the sequenced
                // command and log. Explicit empty quotes already fail admission.
                purchase.OfferId = string.Empty;
            }
        }
    }
}
