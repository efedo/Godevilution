using Devilution.Client.PresentationAssets;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Devilution.Client;

/** A CanvasTexture carries native indices alongside the original RGBA and opacity.
 * CanvasItem's nearest-filtered specular sampler exposes the indices to the world shader. */
internal static class NativeWorldAtlasTexture
{
    // Masks of the atlases bound from their files. A lazy one belongs to an imported texture (player art), whose PNG a
    // worker decodes when the actor is first drawn, never the frame that asks for the mask.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture2D, Lazy<Task<NativeAtlasOpacity?>>> opacity = new();

    internal static Texture2D Bind(Texture2D diffuse, string path)
    {
        var png = Read(path);
        if (png is null) return diffuse;
        var texture = Bind(diffuse, png);
        opacity.AddOrUpdate(texture, new(() => Task.Run(() => Decode(path))));
        return texture;
    }

    private static byte[]? Read(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        return file is null || file.GetLength() is 0 or > 128 * 1024 * 1024 ? null : file.GetBuffer((long)file.GetLength());
    }

    private static NativeAtlasOpacity? Decode(string path)
    {
        using var image = new Image();
        if (Read(path) is not { } png || image.LoadPngFromBuffer(png) != Error.Ok) return null;
        return Mask(image, NativeWorldAtlasIndices.Decode(png, image.GetWidth(), image.GetHeight()));
    }

    private static NativeAtlasOpacity? Mask(Image image, byte[]? indices)
    {
        // Decoded PNG atlases are RGBA8, so the raster is normally read once without a converted copy.
        if (image.IsCompressed()) return null;
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        return NativeAtlasOpacity.FromRgba(image.GetWidth(), image.GetHeight(), image.GetData(), indices);
    }

    /** A white texture of an outline mask, for drawing in any colour. */
    internal static ImageTexture OutlineTexture(byte[] outline, int width, int height)
    {
        var pixels = new byte[outline.Length * 4];
        for (var i = 0; i < outline.Length; i++)
            if (outline[i] != 0) pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = pixels[i * 4 + 3] = 255;
        using var image = Image.CreateFromData(width + 2, height + 2, false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    /** The cursor's masks of an atlas bound from its file; null without one, and while a worker decodes it. */
    internal static NativeAtlasOpacity? Opacity(Texture2D texture)
        => opacity.TryGetValue(texture, out var mask) && mask.Value is { IsCompletedSuccessfully: true } ready ? ready.Result : null;

    /** Starts the decoding of a mask that is not there yet. */
    internal static void PrepareOpacity(Texture2D texture)
    {
        if (opacity.TryGetValue(texture, out var mask)) _ = mask.Value;
    }

    internal static bool OpacityPending(Texture2D texture) => opacity.TryGetValue(texture, out var mask) && !mask.Value.IsCompleted;

    /** Binds a decoded atlas and keeps its masks for cursor.cpp pixel selection and the hover outlines. */
    internal static Texture2D Bind(Image image, byte[] png)
    {
        var indices = NativeWorldAtlasIndices.Decode(png, image.GetWidth(), image.GetHeight());
        var texture = WithIndices(ImageTexture.CreateFromImage(image), indices);
        var mask = Mask(image, indices);
        opacity.AddOrUpdate(texture, new(() => Task.FromResult(mask)));
        return texture;
    }

    /** Keeps the masks of a texture that needs no index plane of its own (Town residents). */
    internal static void KeepMask(Texture2D texture, Image image, byte[] png)
    {
        var mask = Mask(image, NativeWorldAtlasIndices.Decode(png, image.GetWidth(), image.GetHeight()));
        opacity.AddOrUpdate(texture, new(() => Task.FromResult(mask)));
    }

    internal static Texture2D Bind(Texture2D diffuse, byte[] png)
        => WithIndices(diffuse, NativeWorldAtlasIndices.Decode(png, diffuse.GetWidth(), diffuse.GetHeight()));

    private static Texture2D WithIndices(Texture2D diffuse, byte[]? indices)
    {
        if (indices is null) return diffuse;
        // Green distinguishes private index data from the renderer's white default specular texture.
        var pixels = new byte[indices.Length * 2];
        for (var i = 0; i < indices.Length; i++) pixels[i * 2] = indices[i];
        using var image = Image.CreateFromData(diffuse.GetWidth(), diffuse.GetHeight(), false, Image.Format.Rg8, pixels);
        return new CanvasTexture {
            DiffuseTexture = diffuse, SpecularTexture = ImageTexture.CreateFromImage(image),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
    }
}
