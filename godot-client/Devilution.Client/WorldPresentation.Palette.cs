using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    // The intermediate viewport stores both light samples and their weight. Alpha is a tag:
    // 1 = palette indices, 1/2 = an ordinary RGBA fallback, 0 = untouched background.
    private const string NativeIndexDecodeShader = """
        uniform sampler2D native_palette_lookup : source_color, filter_nearest, repeat_disable;
        uniform int native_palette_phase = 0;

        int native_byte(float value) { return int(round(value * 255.0)); }
        vec3 native_display_color(float value) {
            return texelFetch(native_palette_lookup, ivec2(native_byte(value), native_palette_phase * 18 + 16), 0).rgb;
        }
        vec3 native_decode(vec4 pixel) {
            if (pixel.a > 0.75) {
                return mix(native_display_color(pixel.r), native_display_color(pixel.g), pixel.b);
            }
            return pixel.rgb;
        }
        """;

    private const string NativePaletteShader = NativeIndexDecodeShader + "\n" + """
        uniform bool native_indexed_palette = false;
        instance uniform bool native_infravision = false;
        instance uniform bool native_sprite = false;
        varying vec4 native_draw_modulate;

        #ifdef NATIVE_INDEXED_SURFACE
        uniform sampler2D native_blend_lookup : filter_nearest, repeat_disable;
        uniform sampler2D native_screen_copy : hint_screen_texture, filter_nearest, repeat_disable;
        uniform bool native_cycle_blend = false;
        instance uniform bool native_rgba_overlay = false;
        int native_blend_axis(float index) {
            int value = native_byte(index);
            if (native_cycle_blend && value >= 1 && value <= 31) {
                return 1 + (value - 1 + native_palette_phase) % 31;
            }
            return value;
        }
        float native_blend_index(float front, float behind) {
            return texelFetch(native_blend_lookup, ivec2(native_blend_axis(front), native_blend_axis(behind)), 0).r;
        }
        #endif

        vec4 native_shade(vec4 rgba, vec2 indexed, float level, bool blend, vec2 screen_uv) {
            float low = floor(level);
            vec4 a = vec4(0.0);
            vec4 b = vec4(0.0);
            bool indexed_art = native_indexed_palette && indexed.g < 0.5;
            vec3 shaded = rgba.rgb;
            if (indexed_art) {
                int column = native_byte(indexed.r);
                int first = native_palette_phase * 18;
                int row = native_unlit ? (native_infravision ? 17 : 16)
                    : (native_sprite && low == 0.0 ? 16 : int(low));
                a = texelFetch(native_palette_lookup, ivec2(column, first + row), 0);
                b = a;
                if (low != level) {
                    b = texelFetch(native_palette_lookup, ivec2(column, first + int(min(low + 1.0, 15.0))), 0);
                }
                shaded = native_draw_modulate.rgb * mix(a.rgb, b.rgb, fract(level));
            } else if (!native_unlit) {
                float lo = texture(native_light_luminance, vec2((low + 0.5) / 16.0, 0.5)).r;
                float hi = texture(native_light_luminance, vec2((min(low + 1.0, 15.0) + 0.5) / 16.0, 0.5)).r;
                shaded *= mix(lo, hi, fract(level));
            }
            #ifdef NATIVE_INDEXED_SURFACE
            if (rgba.a == 0.0) { discard; }
            bool can_keep_index = indexed_art && all(equal(native_draw_modulate.rgb, vec3(1.0))) && rgba.a == 1.0;
            if (blend || native_rgba_overlay && rgba.a != 1.0) {
                vec4 behind = textureLod(native_screen_copy, screen_uv, 0.0);
                if (can_keep_index && (behind.a > 0.75 || behind.a == 0.0)) {
                    // Smooth mode retains the source's two light samples. A destination between
                    // samples supplies its nearest native index; native mode has one exact index.
                    float destination = behind.b < 0.5 ? behind.r : behind.g;
                    return vec4(native_blend_index(a.a, destination), native_blend_index(b.a, destination), fract(level), 1.0);
                }
                return vec4(mix(native_decode(behind), shaded, rgba.a * (blend ? 0.5 : 1.0)), 0.5);
            }
            if (can_keep_index) { return vec4(a.a, b.a, fract(level), 1.0); }
            return vec4(shaded, 0.5);
            #else
            return vec4(shaded, rgba.a * (blend ? 0.5 : 1.0));
            #endif
        }
        """;

    private const string NativeTransparencyShader = """
        instance uniform int native_wall_mask = 0;
        bool native_wall_blends() {
            if (native_wall_mask == 0) { return false; }
            if (native_wall_mask == 1) { return true; }
            vec2 bottom = native_light_origin + vec2((native_light_cell.x - native_light_cell.y) * 32.0,
                (native_light_cell.x + native_light_cell.y) * 16.0 + 15.0);
            vec2 pixel = native_canvas_position - bottom;
            float row = floor(1.0 - pixel.y);
            float column = floor(pixel.x);
            return native_wall_mask == 2 ? column + 32.0 < 2.0 * row - 32.0 : column >= 64.0 - 2.0 * row;
        }
        """;

    private static readonly StringName IndexedPaletteParameter = "native_indexed_palette",
        PaletteLookupParameter = "native_palette_lookup", PalettePhaseParameter = "native_palette_phase",
        InfravisionParameter = "native_infravision", SpriteLightParameter = "native_sprite",
        PaletteBlendParameter = "native_blend_lookup", PaletteBlendCycleParameter = "native_cycle_blend";
    private bool drawingInfraredActor;
    private bool nativePaletteActive;
    private readonly NativeWorldPaletteCycle nativePaletteCycle = new();
    private NativeUiAssets? nativePaletteAssets;
    private ImageTexture? nativePaletteLookup, nativePaletteBlend;
    private Shader? nativeIndexedSteppedShader, nativeIndexedSmoothShader, nativeSteppedShader, nativeSmoothShader;
    private uint? nativePaletteLevel;
    private int? nativePaletteRoll;
    private string? nativePalettePath;
    internal string? ActiveNativeDungeonPalette
        => nativePaletteActive && nativePaletteLevel.HasValue ? nativePalettePath : null;
    private ShaderMaterial? nativePaletteMaterial;
    private int nativePalettePhase = -1;
    internal bool NativeColorCycling { get; set; } = true;

    private void RefreshNativePalette(ShaderMaterial material, uint level, ulong completedTick, bool nativeScene)
    {
        var artDepth = currentLevel.NativeRenderDepth ?? level;
        if (!nativeScene || artDepth == 0 || artDepth > 16) {
            if (!ReferenceEquals(nativePaletteMaterial, material) || nativePaletteActive)
                material.SetShaderParameter(IndexedPaletteParameter, false);
            SetPaletteShader(material, indexed: false);
            nativePaletteMaterial = material;
            nativePaletteActive = false;
            return;
        }
        var location = (NativeSceneLocation)((artDepth - 1) / 4 + 1);
        var roll = currentLevel.NativePaletteVariant;
        if (nativePaletteLevel != level || nativePaletteRoll != roll) {
            nativePaletteLevel = level;
            nativePaletteRoll = roll;
            nativePaletteMaterial = null;
            nativePaletteLookup?.Dispose();
            nativePaletteBlend?.Dispose();
            nativePaletteLookup = nativePaletteBlend = null;
            var catalog = (nativePaletteAssets ??= new()).Catalog;
            var variant = roll ?? NativeWorldPalette.SelectVariant(artDepth, currentLevel.NativeMegaTileLayer);
            nativePalettePath = level == Devilution.Protocol.NativeSetLevelPresentation.PoisonedWaterLevelId
                ? variant == 2 ? "levels/l3data/l3pwater.pal" : "levels/l3data/l3pfoul.pal"
                : NativeWorldPalette.Path(location, variant);
            if (catalog is not null && catalog.Palette(nativePalettePath) is { IsEmpty: false } palette
                && catalog.Translation(NativeWorldPalette.InfraTranslation) is { Length: 256 } infra) {
                var pixels = NativeWorldPalette.BuildLookup(location, palette.Span, infra.Span);
                using var image = Image.CreateFromData(256, pixels.Length / 1024, false, Image.Format.Rgba8, pixels);
                nativePaletteLookup = ImageTexture.CreateFromImage(image);
                using var blend = Image.CreateFromData(256, 256, false, Image.Format.R8,
                    NativeWallPaletteBlend.Build(location, palette.Span));
                nativePaletteBlend = ImageTexture.CreateFromImage(blend);
            }
        }
        var phase = nativePaletteCycle.Advance(level, location, completedTick, NativeColorCycling);
        if (!ReferenceEquals(nativePaletteMaterial, material) || nativePaletteActive != (nativePaletteLookup is not null)) {
            nativePaletteMaterial = material;
            nativePaletteActive = nativePaletteLookup is not null;
            SetPaletteShader(material, nativePaletteActive);
            material.SetShaderParameter(IndexedPaletteParameter, nativePaletteActive);
            if (nativePaletteLookup is not null) {
                material.SetShaderParameter(PaletteLookupParameter, nativePaletteLookup);
                material.SetShaderParameter(PaletteBlendParameter, nativePaletteBlend!);
                material.SetShaderParameter(PaletteBlendCycleParameter, location == NativeSceneLocation.Caves);
            }
            nativePalettePhase = -1;
        }
        if (nativePaletteLookup is not null && nativePalettePhase != phase) {
            material.SetShaderParameter(PalettePhaseParameter, phase);
            nativePalettePhase = phase;
        }
    }

    private void SetPaletteShader(ShaderMaterial material, bool indexed)
    {
        Shader desired;
        if (SmoothLighting) desired = indexed ? nativeIndexedSmoothShader ??= IndexedShader(SmoothDungeonLightingShader)
            : nativeSmoothShader ??= new Shader { Code = SmoothDungeonLightingShader };
        else desired = indexed ? nativeIndexedSteppedShader ??= IndexedShader(DungeonLightingShader)
            : nativeSteppedShader ??= new Shader { Code = DungeonLightingShader };
        if (!ReferenceEquals(material.Shader, desired)) material.Shader = desired;
    }

    private static Shader IndexedShader(string source) => new() {
        Code = source.Replace("shader_type canvas_item;",
            "shader_type canvas_item;\nrender_mode blend_disabled;\n#define NATIVE_INDEXED_SURFACE", StringComparison.Ordinal),
    };

    private void ResetNativePaletteEpoch()
    {
        nativePaletteCycle.Reset();
        nativePaletteLevel = null;
    }
}
