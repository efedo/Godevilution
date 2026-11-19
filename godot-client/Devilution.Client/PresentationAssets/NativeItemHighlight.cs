using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal static class NativeItemHighlight
{
    /** Item::GetOutlineColor uses gold for Gold/uniques and blue for magic. */
    internal static int ColorIndex(ItemStateSnapshot state)
        => ItemPresentationStyle.Resolve(state) == Protocol.ItemPresentationKind.Gold || state.Magical == 2
            ? 197 : state.Magical == 1 ? 181 : 245;

}
