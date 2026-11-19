namespace Devilution.Client.PresentationAssets;

public static class NativeItemOutlineRaster
{
    /** ClxDrawOutlineSkipColorZero emits the four-neighbour border of nonzero, opaque indices. */
    public static byte[] Mask(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> opacity, int width, int height)
    {
        if (indices.Length != checked(width * height) || opacity.Length != indices.Length)
            throw new ArgumentException("Invalid native item raster.");
        var stride = width + 2;
        var result = new byte[stride * (height + 2)];
        for (var y = -1; y <= height; y++) {
            for (var x = -1; x <= width; x++) {
                if (Visible(indices, opacity, width, height, x, y)
                    || !(Visible(indices, opacity, width, height, x - 1, y) || Visible(indices, opacity, width, height, x + 1, y)
                        || Visible(indices, opacity, width, height, x, y - 1) || Visible(indices, opacity, width, height, x, y + 1)))
                    continue;
                result[(y + 1) * stride + x + 1] = 255;
            }
        }
        return result;
    }

    private static bool Visible(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> opacity, int width, int height, int x, int y)
        => (uint)x < width && (uint)y < height && opacity[y * width + x] != 0 && indices[y * width + x] != 0;
}
