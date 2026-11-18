using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Devilution.Diablo;

/** Full offer identity survives save/replay without persisting a second stock model. */
internal static class StoreOfferIdentity
{
    private sealed record Identity(string Value);
    private static readonly ConditionalWeakTable<StoreItem, Identity> Cache = new();

    internal static string Get(StoreItem item) => Cache.GetValue(item, static current => new Identity(
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(current))).ToLowerInvariant())).Value;
}
