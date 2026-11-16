using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativePlayerArt;

namespace Devilution.Tools.NativeMonsterArt;

public static partial class NativeMonsterArtCompiler
{
    private sealed record PackedVariant(int AtlasId, IReadOnlyList<NativeMonsterFrameRegion> Frames);

    /** Keep the old eight-row atlas byte-identical when it fits; otherwise page directions/frames at the same 4-Mpixel bound. */
    private static PackedVariant PackVariant(NativeCl2Sheet sheet, int nativeWidth, NativePlayerPalette palette,
        byte[]? baseTrn, byte[]? uniqueTrn, string staging, List<NativeMonsterAtlas> atlases,
        Dictionary<string, int> atlasByHash, ref long pixels)
    {
        var frameCount = sheet.Directions[0].Count;
        var cellWidth = sheet.Directions.SelectMany(d => d).Max(f => f.Width);
        var cellHeight = sheet.Directions.SelectMany(d => d).Max(f => f.Height);
        var fits = (long)cellWidth * frameCount <= NativePlayerArtPng.MaximumAtlasDimension
            && (long)cellHeight * 8 <= NativePlayerArtPng.MaximumAtlasDimension
            && (long)cellWidth * frameCount * cellHeight * 8 <= NativePlayerArtPng.MaximumAtlasPixels;
        var regions = new List<NativeMonsterFrameRegion>(8 * frameCount);
        var first = -1;
        if (fits) Add(sheet, 0, 0, paged: false, ref pixels);
        else {
            var perPage = (int)Math.Min(NativePlayerArtPng.MaximumAtlasDimension / cellWidth,
                NativePlayerArtPng.MaximumAtlasPixels / ((long)cellWidth * cellHeight));
            if (cellHeight > NativePlayerArtPng.MaximumAtlasDimension || perPage < 1)
                throw new InvalidDataException("One native monster frame exceeds a bounded atlas page.");
            for (var direction = 0; direction < 8; direction++) for (var frame = 0; frame < frameCount; frame += perPage)
                Add(new([sheet.Directions[direction].Skip(frame).Take(perPage).ToArray()]), direction, frame, paged: true, ref pixels);
        }
        return new(first, regions);

        void Add(NativeCl2Sheet group, int directionStart, int frameStart, bool paged, ref long totalPixels)
        {
            var width = group.Directions.SelectMany(d => d).Max(f => f.Width);
            var height = group.Directions.SelectMany(d => d).Max(f => f.Height);
            var count = group.Directions[0].Count;
            var png = NativePlayerArtPng.EncodeAtlas(group, palette, baseTrn is null ? (ReadOnlyMemory<byte>?)null : new ReadOnlyMemory<byte>(baseTrn),
                uniqueTrn is null ? (ReadOnlyMemory<byte>?)null : new ReadOnlyMemory<byte>(uniqueTrn), allowPartialDirections: paged);
            var hash = NativeMonsterCatalogFormat.Sha256(png);
            if (!atlasByHash.TryGetValue(hash, out var id)) {
                id = atlases.Count; totalPixels = checked(totalPixels + (long)width * count * height * group.Directions.Count);
                if (totalPixels > MaximumPackPixels || id >= 2048) throw new InvalidDataException("Native monster atlas pack exceeds its pixel/count bound.");
                var path = $"sprites/{id}.png"; File.WriteAllBytes(Path.Combine(staging, path), png);
                atlases.Add(new(id, path, width * count, height * group.Directions.Count, hash)); atlasByHash.Add(hash, id);
            }
            if (first < 0) first = id;
            for (var d = 0; d < group.Directions.Count; d++) for (var f = 0; f < count; f++) {
                var raster = group.Directions[d][f];
                regions.Add(new(directionStart + d, frameStart + f, f * width, d * height + height - raster.Height,
                    raster.Width, raster.Height, -(nativeWidth / 2), 1 - raster.Height) { AtlasId = paged ? id : null });
            }
        }
    }
}
