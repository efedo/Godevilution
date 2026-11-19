using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private const string NativePaletteShader = """
        uniform bool native_indexed_palette = false;
        uniform sampler2D native_palette_lookup : source_color, filter_nearest, repeat_disable;
        uniform int native_palette_phase = 0;
        instance uniform bool native_infravision = false;
        instance uniform bool native_sprite = false;
        varying vec4 native_draw_modulate;

        vec3 native_palette_color(vec3 rgba, vec2 indexed, float level) {
            if (!native_indexed_palette || indexed.g > 0.5) {
                if (native_unlit) { return rgba; }
                float low = floor(level);
                float a = texture(native_light_luminance, vec2((low + 0.5) / 16.0, 0.5)).r;
                if (low == level) { return rgba * a; }
                float b = texture(native_light_luminance, vec2((min(low + 1.0, 15.0) + 0.5) / 16.0, 0.5)).r;
                return rgba * mix(a, b, fract(level));
            }
            int column = int(round(indexed.r * 255.0));
            int first = native_palette_phase * 18;
            if (native_unlit) {
                return native_draw_modulate.rgb * texelFetch(native_palette_lookup,
                    ivec2(column, first + (native_infravision ? 17 : 16)), 0).rgb;
            }
            int low = int(floor(level));
            vec3 a = texelFetch(native_palette_lookup, ivec2(column, first + (native_sprite && low == 0 ? 16 : low)), 0).rgb;
            if (float(low) == level) { return native_draw_modulate.rgb * a; }
            vec3 b = texelFetch(native_palette_lookup, ivec2(column, first + min(low + 1, 15)), 0).rgb;
            return native_draw_modulate.rgb * mix(a, b, fract(level));
        }
        """;

    private static readonly StringName IndexedPaletteParameter = "native_indexed_palette",
        PaletteLookupParameter = "native_palette_lookup", PalettePhaseParameter = "native_palette_phase",
        InfravisionParameter = "native_infravision", SpriteLightParameter = "native_sprite";
    private bool drawingInfraredActor;
    private bool nativePaletteActive;
    private readonly NativeWorldPaletteCycle nativePaletteCycle = new();
    private NativeUiAssets? nativePaletteAssets;
    private ImageTexture? nativePaletteLookup;
    private uint? nativePaletteLevel;
    private string? nativePalettePath;
    internal string? ActiveNativeDungeonPalette
        => nativePaletteActive && nativePaletteLevel.HasValue ? nativePalettePath : null;
    private ShaderMaterial? nativePaletteMaterial;
    private int nativePalettePhase = -1;

    private void RefreshNativePalette(ShaderMaterial material, uint level, double tick, bool nativeScene)
    {
        if (!nativeScene || level == 0 || level > 16) {
            if (!ReferenceEquals(nativePaletteMaterial, material) || nativePaletteActive)
                material.SetShaderParameter(IndexedPaletteParameter, false);
            nativePaletteMaterial = material;
            nativePaletteActive = false;
            return;
        }
        var location = (NativeSceneLocation)((level - 1) / 4 + 1);
        if (nativePaletteLevel != level) {
            nativePaletteLevel = level;
            nativePaletteMaterial = null;
            nativePaletteLookup?.Dispose();
            nativePaletteLookup = null;
            var catalog = (nativePaletteAssets ??= new()).Catalog;
            var variant = NativeWorldPalette.SelectVariant(level, currentLevel.NativeMegaTileLayer);
            nativePalettePath = NativeWorldPalette.Path(location, variant);
            if (catalog is not null && catalog.Palette(nativePalettePath) is { IsEmpty: false } palette
                && catalog.Translation(NativeWorldPalette.InfraTranslation) is { Length: 256 } infra) {
                var pixels = NativeWorldPalette.BuildLookup(location, palette.Span, infra.Span);
                using var image = Image.CreateFromData(256, pixels.Length / 768, false, Image.Format.Rgb8, pixels);
                nativePaletteLookup = ImageTexture.CreateFromImage(image);
            }
        }
        var phase = nativePaletteCycle.Advance(level, location, tick);
        if (!ReferenceEquals(nativePaletteMaterial, material) || nativePaletteActive != (nativePaletteLookup is not null)) {
            nativePaletteMaterial = material;
            nativePaletteActive = nativePaletteLookup is not null;
            material.SetShaderParameter(IndexedPaletteParameter, nativePaletteActive);
            if (nativePaletteLookup is not null) material.SetShaderParameter(PaletteLookupParameter, nativePaletteLookup);
            nativePalettePhase = -1;
        }
        if (nativePaletteLookup is not null && nativePalettePhase != phase) {
            material.SetShaderParameter(PalettePhaseParameter, phase);
            nativePalettePhase = phase;
        }
    }

    private void ResetNativePaletteEpoch()
    {
        nativePaletteCycle.Reset();
        nativePaletteLevel = null;
    }
}
