namespace Devilution.Client.PresentationAssets;

/**
 * Two bits per atlas pixel: opaque where the decoded RGBA pixel is not transparent (IsPointWithinClx), and drawn where
 * it is opaque and not palette index 0 (ClxDrawOutlineSkipColorZero). An atlas without an index plane has no index 0.
 */
internal sealed class NativeAtlasOpacity
{
    private readonly byte[] bits;
    private readonly byte[] drawn;

    private NativeAtlasOpacity(int width, int height, byte[] bits, byte[] drawn)
    {
        Width = width;
        Height = height;
        this.bits = bits;
        this.drawn = drawn;
    }

    internal int Width { get; }
    internal int Height { get; }

    /** Builds the masks from tightly packed RGBA8 pixels and the atlas's palette indices, if it carries them. */
    internal static NativeAtlasOpacity FromRgba(int width, int height, ReadOnlySpan<byte> rgba, ReadOnlySpan<byte> indices = default)
    {
        if (width <= 0 || height <= 0 || rgba.Length != checked(width * height * 4)
            || !indices.IsEmpty && indices.Length != width * height)
            throw new ArgumentException("Invalid atlas raster.");
        var bits = new byte[(width * height + 7) / 8];
        var drawn = indices.IsEmpty ? bits : new byte[bits.Length];
        for (var pixel = 0; pixel < width * height; pixel++) {
            if (rgba[pixel * 4 + 3] == 0) continue;
            var bit = (byte)(1 << (pixel & 7));
            bits[pixel >> 3] |= bit;
            if (!indices.IsEmpty && indices[pixel] != 0) drawn[pixel >> 3] |= bit;
        }
        return new(width, height, bits, drawn);
    }

    internal bool IsOpaque(int x, int y) => Has(bits, x, y);

    /**
     * The four-neighbour outline (width+2 by height+2) of a region, or null outside the atlas. The world skips colour 0
     * (ClxDrawOutlineSkipColorZero); item icons follow every opaque pixel (ClxDrawOutline).
     */
    internal byte[]? Outline(int x, int y, int width, int height, bool skipColorZero = true)
    {
        if (width <= 0 || height <= 0 || x < 0 || y < 0 || x + width > Width || y + height > Height) return null;
        var region = new byte[width * height];
        for (var row = 0; row < height; row++)
            for (var column = 0; column < width; column++)
                if (Has(skipColorZero ? drawn : bits, x + column, y + row)) region[row * width + column] = 255;
        return NativeItemOutlineRaster.Mask(region, region, width, height);
    }

    private bool Has(byte[] mask, int x, int y)
        => x >= 0 && y >= 0 && x < Width && y < Height && (mask[(y * Width + x) >> 3] & (1 << ((y * Width + x) & 7))) != 0;
}
