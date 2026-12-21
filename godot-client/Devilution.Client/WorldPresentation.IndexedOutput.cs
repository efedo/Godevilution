using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private const string NativeIndexedOutputShader = "shader_type canvas_item;\n" + NativeIndexDecodeShader + "\n" + """
        uniform sampler2D native_death_translation : filter_nearest, repeat_disable;
        uniform bool native_death_red = false;
        uniform bool native_death_hell = false;

        float native_red_index(float encoded) {
            int index = native_byte(encoded);
            return native_death_hell && index < 32
                ? encoded : texelFetch(native_death_translation, ivec2(index, 0), 0).r;
        }

        // Each index texel decodes to its display colour first; PixelScaling then filters the colours for the zoom.
        vec4 scaled_fetch(sampler2D source, ivec2 texel) {
            vec4 encoded = texelFetch(source, texel, 0);
            if (native_death_red && encoded.a > 0.75) {
                encoded.r = native_red_index(encoded.r);
                encoded.g = native_red_index(encoded.g);
            }
            return vec4(encoded.a == 0.0 ? vec3(9.0, 9.0, 20.0) / 255.0 : native_decode(encoded), 1.0);
        }
        """ + PixelScaling.FilterShader + """

        void fragment() {
            // The footprint comes from the stage: fwidth is defined in fragment(), not in helper functions.
            vec2 p = UV * vec2(textureSize(TEXTURE, 0));
            COLOR = scaled_sample(TEXTURE, UV, textureSize(TEXTURE, 0), fwidth(p));
        }
        """;
    private static readonly StringName RgbaOverlayParameter = "native_rgba_overlay";
    private static readonly StringName ScaledFilterParameter = "scaled_filter";
    private ClientScalingFilter scalingFilter;
    private int appliedScaledFilter = -1;

    /**
     * The options' scaling filter for the indexed world's resolve shader. Direct draws stay nearest: their textures may
     * hold palette indices, which no texture filter may blend.
     */
    internal ClientScalingFilter ScalingFilter {
        get => scalingFilter;
        set {
            scalingFilter = value;
            ApplyScaledFilter();
        }
    }

    private void ApplyScaledFilter()
    {
        var mode = PixelScaling.Mode(scalingFilter);
        if (indexedWorldResolve is null || appliedScaledFilter == mode) return;
        appliedScaledFilter = mode;
        indexedWorldResolve.SetShaderParameter(ScaledFilterParameter, mode);
    }
    private SubViewport? indexedWorld;
    private TextureRect? indexedWorldOutput;
    private ShaderMaterial? indexedWorldResolve;
    private RetainedSceneCanvas? indexedWorldRoot;
    private ImageTexture? indexedWorldPalette;
    private int indexedWorldPhase = -1;
    private Vector2I indexedWorldSize;
    private BackBufferCopy? indexedPreviewCopy;
    private ImageTexture? indexedDeathTranslation;
    private bool indexedDeathRed, indexedDeathHell;

    // RedBack applies the pause TRN to the composed world indices, after lighting and blending.
    internal bool SetNativeDeathPalette(bool enabled, bool hell, ReadOnlyMemory<byte> translation)
    {
        if (indexedWorldResolve is null) return false;
        var active = enabled && nativePaletteActive && translation.Length == 256;
        if (active && indexedDeathTranslation is null) {
            using var image = Image.CreateFromData(256, 1, false, Image.Format.R8, translation.ToArray());
            indexedDeathTranslation = ImageTexture.CreateFromImage(image);
            indexedWorldResolve.SetShaderParameter("native_death_translation", indexedDeathTranslation);
        }
        if (indexedDeathRed != active) {
            indexedDeathRed = active;
            indexedWorldResolve.SetShaderParameter("native_death_red", active);
        }
        if (active && indexedDeathHell != hell) {
            indexedDeathHell = hell;
            indexedWorldResolve.SetShaderParameter("native_death_hell", hell);
        }
        return active;
    }
    private (BackBufferCopy Copy, Rect2? Bounds)? indexedPreviewBinding;

    // Keep the retained scene unchanged. The viewport carries its index buffer separately
    // from HUD, brightness and fallback canvases, and resolves the palette in one draw.
    private void BindIndexedWorld(RetainedSceneCanvas root)
    {
        if (!nativePaletteActive || nativePaletteLookup is null || Material is not ShaderMaterial material) {
            DisableIndexedWorld();
            return;
        }
        if (indexedWorld is null) {
            indexedWorld = new SubViewport { Name = "NativeIndexedWorld", Disable3D = true, TransparentBg = true,
                GuiDisableInput = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
            AddChild(indexedWorld);
            indexedWorldResolve = new ShaderMaterial { Shader = new Shader { Code = NativeIndexedOutputShader } };
            indexedWorldOutput = new TextureRect { Name = "NativeIndexedOutput", Texture = indexedWorld.GetTexture(),
                Material = indexedWorldResolve, TextureFilter = TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore };
            AddChild(indexedWorldOutput);
            ApplyScaledFilter();
        }
        if (!ReferenceEquals(indexedWorldRoot, root)) {
            root.Reparent(indexedWorld, keepGlobalTransform: false);
            root.UseParentMaterial = false;
            indexedWorldRoot = root;
            indexedWorld.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            indexedWorldOutput!.Show();
        }
        if (!ReferenceEquals(root.Material, material)) root.Material = material;
        var size = CoveredSize();
        var dimensions = new Vector2I(Math.Max(2, Mathf.CeilToInt(size.X)), Math.Max(2, Mathf.CeilToInt(size.Y)));
        if (indexedWorldSize != dimensions) {
            indexedWorldSize = dimensions;
            indexedWorld.Size = dimensions;
            indexedWorldOutput!.Size = dimensions;
        }
        if (!ReferenceEquals(indexedWorldPalette, nativePaletteLookup)) {
            indexedWorldPalette = nativePaletteLookup;
            indexedWorldResolve!.SetShaderParameter(PaletteLookupParameter, nativePaletteLookup);
        }
        if (indexedWorldPhase != nativePalettePhase) {
            indexedWorldPhase = nativePalettePhase;
            indexedWorldResolve!.SetShaderParameter(PalettePhaseParameter, nativePalettePhase);
        }
    }

    partial void DisableIndexedWorld()
    {
        if (indexedWorldRoot is not { } root) return;
        indexedWorldRoot = null;
        if (GodotObject.IsInstanceValid(root) && !root.IsQueuedForDeletion()) {
            root.Reparent(this, keepGlobalTransform: false);
            root.UseParentMaterial = true;
            root.Material = null;
        }
        indexedWorldOutput!.Hide();
        indexedWorld!.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        QueueRedraw();
    }

    private static BackBufferCopy CopyBefore(CanvasItem canvas)
    {
        // In tree order the copy must follow the previous wall/actor and precede this draw.
        var copy = new BackBufferCopy { ShowBehindParent = true, CopyMode = BackBufferCopy.CopyModeEnum.Disabled };
        canvas.AddChild(copy);
        return copy;
    }

    private void RefreshPreviewCopy()
    {
        if (indexedPreviewCopy is not { } copy) return;
        Rect2? bounds = null;
        if (indexedWorldRoot is not null && nativeSceneViewport is { } view && targetPreview is { } tile
            && AllowHelperOverlay(HelperOverlayKind.TargetPreview)) {
            var (x, y) = view.WorldToScreen(tile.X, tile.Y);
            bounds = new Rect2((float)x - 34, (float)y - 18, 68, 36);
        }
        if (indexedPreviewBinding == (copy, bounds)) return;
        indexedPreviewBinding = (copy, bounds);
        if (bounds is { } rect) copy.Rect = rect;
        copy.CopyMode = bounds.HasValue ? BackBufferCopy.CopyModeEnum.Rect : BackBufferCopy.CopyModeEnum.Disabled;
    }
}
