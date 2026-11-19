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
