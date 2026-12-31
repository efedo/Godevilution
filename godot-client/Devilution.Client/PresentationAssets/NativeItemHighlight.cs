using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal static class NativeItemHighlight
{
    /** Item::GetOutlineColor uses gold for Gold/uniques and blue for magic. */
    internal static int ColorIndex(ItemStateSnapshot state)
        => ItemPresentationStyle.Resolve(state) == Protocol.ItemPresentationKind.Gold || state.Magical == 2
            ? 197 : state.Magical == 1 ? 181 : 245;

    /** GetOutlineColor(item, checkReq): red first for an item the hero cannot use. */
    internal static int OutlineColor(ItemStateSnapshot state, bool checkRequirements)
        => checkRequirements && !state.StatFlag ? 229 : ColorIndex(state);

}
