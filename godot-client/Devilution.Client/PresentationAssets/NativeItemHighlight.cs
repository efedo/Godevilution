using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal static class NativeItemHighlight
{
    /** Item::GetOutlineColor uses gold for Gold/uniques and blue for magic. */
    internal static int ColorIndex(ItemStateSnapshot state)
        => ItemPresentationStyle.Resolve(state) == Protocol.ItemPresentationKind.Gold || state.Magical == 2
            ? 197 : state.Magical == 1 ? 181 : 245;

    /** ClxDrawOutline emits only orthogonally adjacent transparent pixels, including a one-pixel border. */
    internal static byte[] Outline(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var stride = width + 2;
        var result = new byte[stride * (height + 2) * 4];
        for (var y = -1; y <= height; y++) {
            for (var x = -1; x <= width; x++) {
                if (Opaque(rgba, width, height, x, y)
                    || !(Opaque(rgba, width, height, x - 1, y) || Opaque(rgba, width, height, x + 1, y)
                        || Opaque(rgba, width, height, x, y - 1) || Opaque(rgba, width, height, x, y + 1)))
                    continue;
                var to = ((y + 1) * stride + x + 1) * 4;
                result.AsSpan(to, 4).Fill(255);
            }
        }
        return result;
    }

    private static bool Opaque(ReadOnlySpan<byte> pixels, int width, int height, int x, int y)
        => (uint)x < width && (uint)y < height && pixels[(y * width + x) * 4 + 3] != 0;
}
