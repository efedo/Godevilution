namespace Devilution.Client.PresentationAssets;

/** One bit per atlas pixel: set where the decoded RGBA pixel is not transparent (IsPointWithinClx). */
internal sealed class NativeAtlasOpacity
{
    private readonly byte[] bits;

    private NativeAtlasOpacity(int width, int height, byte[] bits)
    {
        Width = width;
        Height = height;
        this.bits = bits;
    }

    internal int Width { get; }
    internal int Height { get; }

    /** Builds the mask from tightly packed RGBA8 pixels. */
    internal static NativeAtlasOpacity FromRgba(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (width <= 0 || height <= 0 || rgba.Length != checked(width * height * 4))
            throw new ArgumentException("Invalid atlas raster.");
        var bits = new byte[(width * height + 7) / 8];
        for (var pixel = 0; pixel < width * height; pixel++)
            if (rgba[pixel * 4 + 3] != 0) bits[pixel >> 3] |= (byte)(1 << (pixel & 7));
        return new(width, height, bits);
    }

    internal bool IsOpaque(int x, int y)
        => x >= 0 && y >= 0 && x < Width && y < Height && (bits[(y * Width + x) >> 3] & (1 << ((y * Width + x) & 7))) != 0;
}
