using System.IO.Compression;
using static Devilution.Client.PresentationAssets.NativeUiCatalogFormat;

namespace Devilution.Client.PresentationAssets;

/** Uses the same bounded catalog and atlas reader in setup and Godot. */
public sealed class NativeUiPack
{
    private readonly Func<string, int, byte[]?> read;
    public NativeUiCatalog Catalog { get; }

    private NativeUiPack(NativeUiCatalog catalog, Func<string, int, byte[]?> read)
    {
        Catalog = catalog;
        this.read = read;
    }

    public static NativeUiPack Open(Func<string, int, byte[]?> read, string catalogName = FileName)
    {
        var json = read(catalogName, MaximumDocumentBytes)
            ?? throw new InvalidDataException($"Native UI catalog '{catalogName}' is missing or too large.");
        if (!NativeUiCatalog.TryParse(json, out var catalog, out var error))
            throw new InvalidDataException(error);
        return new(catalog!, read);
    }

    public static NativeUiPack OpenDirectory(string directory, string catalogName = FileName)
        => Open((path, limit) => {
            var file = new FileInfo(Path.Combine(directory, path));
            if (!file.Exists || file.Length <= 0 || file.Length > limit) return null;
            using var stream = file.OpenRead();
            if (stream.Length <= 0 || stream.Length > limit) return null;
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }, catalogName);

    /** Call before publishing a new pack or reusing a setup state. */
    public void Preflight() => Preflight(requireHud: false);

    /** Setup reuse requires the native HUD additions even when the viewer can still read A1. */
    public void Preflight(bool requireHud)
    {
        if (requireHud && !Catalog.HasHudMetadata)
            throw new InvalidDataException("Native HUD requires AMP and HUD label metadata.");
        foreach (var sheet in Catalog.Data.Sheets) LoadIndices(sheet.Id);
    }

    public byte[] LoadIndices(string id)
    {
        if (!Catalog.TryGetSheet(id, out var sheet)) throw new InvalidDataException($"Unknown native UI sheet '{id}'.");
        var atlas = sheet.Atlas;
        var compressed = read(atlas.Path, atlas.ByteLength);
        if (compressed is null || compressed.Length != atlas.ByteLength || NativeSpriteCatalogFormat.Sha256(compressed) != atlas.Sha256)
            throw new InvalidDataException($"Native UI atlas '{atlas.Path}' is missing or does not match its catalog.");
        var indices = new byte[checked(atlas.Width * atlas.Height * 2)];
        try {
            using var stream = new ZLibStream(new MemoryStream(compressed, writable: false), CompressionMode.Decompress);
            stream.ReadExactly(indices);
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("Excess decoded pixels.");
            for (var i = 1; i < indices.Length; i += 2)
                if (indices[i] is not (0 or 255)) throw new InvalidDataException("Invalid opacity mask.");
        } catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException) {
            throw new InvalidDataException($"Invalid native UI atlas '{atlas.Path}': {exception.Message}", exception);
        }
        return indices;
    }

    public byte[] LoadRgba(string id, string? activePalette = null, string? translationId = null, bool skipIndexZero = false)
    {
        if (!Catalog.TryGetSheet(id, out var sheet)) throw new InvalidDataException($"Unknown native UI sheet '{id}'.");
        var paletteId = sheet.UsesActivePalette && activePalette is not null ? activePalette : sheet.Palette;
        var palette = Catalog.Palette(paletteId);
        var translation = translationId is null ? default : NativeUiSpellColor.Find(translationId);
        if (translationId is not null && translation.IsEmpty) translation = NativeUiSlotBack.Find(translationId);
        if (translationId is not null && translation.IsEmpty) translation = Catalog.Translation(translationId);
        if (palette.IsEmpty || translationId is not null && translation.IsEmpty)
            throw new InvalidDataException($"Native UI sheet '{id}' has no requested palette '{paletteId}' or TRN '{translationId}'.");
        return Colorize(LoadIndices(id), palette.Span, translation.Span, skipIndexZero);
    }

    /** Applies a native font TRN, then maps opaque indices through the chosen palette. */
    public static byte[] Colorize(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> translation = default,
        bool skipIndexZero = false)
    {
        if (indices.Length % 2 != 0 || indices.Length > MaximumAtlasPixels * 2 || palette.Length != 768
            || (!translation.IsEmpty && translation.Length != 256))
            throw new ArgumentException("Invalid native UI raster, palette or translation.");
        var rgba = new byte[checked(indices.Length * 2)];
        for (int i = 0, pixel = 0; i < indices.Length; i += 2, pixel += 4) {
            var index = indices[i];
            if (indices[i + 1] == 0 || skipIndexZero && index == 0) continue;
            var color = (translation.IsEmpty ? index : translation[index]) * 3;
            palette.Slice(color, 3).CopyTo(rgba.AsSpan(pixel, 3));
            rgba[pixel + 3] = indices[i + 1];
        }
        return rgba;
    }
}
