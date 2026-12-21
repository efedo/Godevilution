namespace Devilution.Client.PresentationAssets;

/**
 * The colour an unlit outline (hover or loot, ClxDrawOutline) writes. A dungeon renders into the indexed world viewport,
 * whose resolve shader decodes every opaque pixel as palette indices: R and G are the two light samples and B mixes
 * them (WorldPresentation.Palette.cs native_decode). An outline there must write its palette index, not the RGB colour;
 * Town and other unindexed scenes take the palette colour itself.
 */
internal static class NativeOutlineInk
{
    internal static (float R, float G, float B, float A) Ink(bool indexedWorld, int paletteIndex, (float R, float G, float B) color)
    {
        if (!indexedWorld) return (color.R, color.G, color.B, 1f);
        var encoded = Math.Clamp(paletteIndex, 0, 255) / 255f;
        return (encoded, encoded, 0f, 1f);
    }
}
