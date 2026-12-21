using Devilution.Client.PresentationAssets;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Devilution.Client;

/** A CanvasTexture carries native indices alongside the original RGBA and opacity.
 * CanvasItem's nearest-filtered specular sampler exposes the indices to the world shader. */
internal static class NativeWorldAtlasTexture
{
    internal static Texture2D Bind(Texture2D diffuse, string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        return file is null || file.GetLength() is 0 or > 128 * 1024 * 1024
            ? diffuse : Bind(diffuse, file.GetBuffer((long)file.GetLength()));
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture2D, NativeAtlasOpacity> opacity = new();

    /** The pixel-selection mask of an atlas bound from its decoded image, or null. */
    internal static NativeAtlasOpacity? Opacity(Texture2D texture)
        => opacity.TryGetValue(texture, out var mask) ? mask : null;

    /** Binds a decoded atlas and keeps its opacity for cursor.cpp pixel selection. */
    internal static Texture2D Bind(Image image, byte[] png)
    {
        var texture = Bind(ImageTexture.CreateFromImage(image), png);
        // Decoded PNG atlases are RGBA8, so the raster is read once without a converted copy.
        if (image.GetFormat() == Image.Format.Rgba8 && !image.IsCompressed())
            opacity.AddOrUpdate(texture, NativeAtlasOpacity.FromRgba(image.GetWidth(), image.GetHeight(), image.GetData()));
        return texture;
    }

    internal static Texture2D Bind(Texture2D diffuse, byte[] png)
    {
        var width = diffuse.GetWidth();
        var height = diffuse.GetHeight();
        if (NativeWorldAtlasIndices.Decode(png, width, height) is not { } indices) return diffuse;
        // Green distinguishes private index data from the renderer's white default specular texture.
        var pixels = new byte[indices.Length * 2];
        for (var i = 0; i < indices.Length; i++) pixels[i * 2] = indices[i];
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rg8, pixels);
        return new CanvasTexture {
            DiffuseTexture = diffuse, SpecularTexture = ImageTexture.CreateFromImage(image),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
    }
}
