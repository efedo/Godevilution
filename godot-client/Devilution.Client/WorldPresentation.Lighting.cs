using Devilution.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;
using System.Runtime.InteropServices;

namespace Devilution.Client;

/** A light texture changes independently of retained geometry; camera motion updates only its sampling origin. */
public partial class WorldPresentation
{
    private const string DungeonLightingShader = """
        shader_type canvas_item;
        uniform sampler2D native_lightmap : filter_nearest, repeat_disable;
        uniform sampler2D native_light_luminance : filter_nearest, repeat_disable;
        uniform vec2 native_light_size = vec2(1.0);
        uniform vec2 native_light_origin = vec2(0.0);
        uniform bool native_isometric = true;
        uniform float native_tile_size = 32.0;
        instance uniform vec2 native_light_cell = vec2(-1.0);
        instance uniform bool native_unlit = false;
        instance uniform int native_light_bias = 0;
        varying vec2 native_canvas_position;
        """ + "\n" + NativePaletteShader + "\n" + NativeTransparencyShader + "\n" + """
        void vertex() {
            native_draw_modulate = COLOR;
            native_canvas_position = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }
        void fragment() {
            float level = 0.0;
            if (!native_unlit) {
                vec2 cell = native_light_cell;
                if (cell.x < 0.0) {
                    vec2 pixel = native_canvas_position - native_light_origin;
                    if (native_isometric) {
                        cell = vec2(pixel.x / 64.0 + pixel.y / 32.0, pixel.y / 32.0 - pixel.x / 64.0);
                        cell = floor(cell + vec2(0.5));
                    } else { cell = floor(pixel / native_tile_size); }
                }
                level = 15.0;
                if (all(greaterThanEqual(cell, vec2(0.0))) && all(lessThan(cell, native_light_size))) {
                    level = floor(texture(native_lightmap, (cell + vec2(0.5)) / native_light_size).r * 15.0 + 0.5);
                }
                level = clamp(level + float(native_light_bias), 0.0, 15.0);
            }
            COLOR = native_shade(COLOR, texture(SPECULAR_SHININESS_TEXTURE, UV).rg, level, native_wall_blends(), SCREEN_UV);
        }
        """;
    private static readonly StringName LightmapParameter = "native_lightmap", LightSizeParameter = "native_light_size",
        LightLuminanceParameter = "native_light_luminance", LightBiasParameter = "native_light_bias",
        LightOriginParameter = "native_light_origin", LightCellParameter = "native_light_cell", UnlitParameter = "native_unlit",
        IsometricParameter = "native_isometric", TileSizeParameter = "native_tile_size";
    private readonly List<NativeLightSource> dungeonSources = new(1024), previousDungeonSources = new(1024);
    private readonly List<ulong> dungeonSourceIds = new(1024), previousDungeonSourceIds = new(1024);
    private NativeDungeonLighting? dungeonLight;
    private uint? dungeonLightLevel;
    private ShaderMaterial? dungeonLightMaterial;
    private Image? dungeonLightImage;
    private ImageTexture? dungeonLightTexture, dungeonLightLuminance, ordinaryLightLuminance, hellLightLuminance;
    private byte[] dungeonLightPixels = [];
    private Vector2? lastLightOrigin;
    private bool? lastLightIsometric;
    private bool lightingWasTown = true;

    private void RefreshDungeonLighting(PlayerSnapshot? player, double tick)
    {
        if (snapshot is null || player is null || !NativeDungeonArtScope.Contains(currentLevel.NativeRenderDepth ?? player.LevelId)
            || currentLevel.Width <= 0 || currentLevel.Height <= 0) {
            if (!lightingWasTown) {
                Material = null;
                DisableIndexedWorld();
            }
            if (!lightingWasTown) ResetNativePaletteEpoch();
            lightingWasTown = true; lightPlayerPose = null;
            return;
        }
        var rebuilt = dungeonLight is null || dungeonLightLevel != player.LevelId || dungeonLight.Width != currentLevel.Width || dungeonLight.Height != currentLevel.Height;
        if (rebuilt) {
            dungeonLight = new(currentLevel.Width, currentLevel.Height); dungeonLightLevel = player.LevelId;
            dungeonLightPixels = new byte[currentLevel.Width * currentLevel.Height]; previousDungeonSources.Clear(); previousDungeonSourceIds.Clear();
            dungeonLightImage?.Dispose(); dungeonLightTexture?.Dispose();
            dungeonLightImage = Image.CreateFromData(currentLevel.Width, currentLevel.Height, false, Image.Format.R8, dungeonLightPixels);
            dungeonLightTexture = ImageTexture.CreateFromImage(dungeonLightImage);
            dungeonLightMaterial ??= new ShaderMaterial { Shader = new Shader { Code = DungeonLightingShader } };
            var hell = NativeDungeonFamilies.Hell.Contains(player.LevelId);
            dungeonLightLuminance = hell ? hellLightLuminance : ordinaryLightLuminance;
            if (dungeonLightLuminance is null) {
                var luminance = new byte[16];
                for (byte level = 0; level < 16; level++) luminance[level] = NativeDungeonLighting.ShadeChannel(level, 255, hell);
                using var image = Image.CreateFromData(16, 1, false, Image.Format.R8, luminance);
                dungeonLightLuminance = ImageTexture.CreateFromImage(image);
                if (hell) hellLightLuminance = dungeonLightLuminance; else ordinaryLightLuminance = dungeonLightLuminance;
            }
            dungeonLightMaterial.SetShaderParameter(LightLuminanceParameter, dungeonLightLuminance);
            dungeonLightMaterial.SetShaderParameter(LightmapParameter, dungeonLightTexture);
            dungeonLightMaterial.SetShaderParameter(LightSizeParameter, new Vector2(currentLevel.Width, currentLevel.Height));
            dungeonLightMaterial.SetShaderParameter(TileSizeParameter, TileSize);
        }
        var preLightChanged = RefreshCavePreLight(currentLevel.NativeRenderDepth ?? player.LevelId);
        var changed = false;
        NativeDungeonLightSources.CollectKnown(snapshot, player.LevelId, Math.Floor(tick), dungeonSources, localVisualPosition, currentLevel.Blocked, currentLevel.Width, dungeonSourceIds, nativePortalPresentation);
        var sources = CollectionsMarshal.AsSpan(dungeonSources);
        var ids = CollectionsMarshal.AsSpan(dungeonSourceIds);
        var identitiesChanged = !ids.SequenceEqual(CollectionsMarshal.AsSpan(previousDungeonSourceIds));
        var resetBlend = rebuilt || lightingWasTown || preLightChanged;
        if (SmoothLighting) resetBlend |= ObserveLightPlayerSnap(player)
            || !NativeDungeonLightSources.CanBlendMovement(CollectionsMarshal.AsSpan(previousDungeonSources),
                CollectionsMarshal.AsSpan(previousDungeonSourceIds), sources, ids);
        else lightPlayerPose = null;
        if (rebuilt || lightingWasTown || preLightChanged || identitiesChanged || !sources.SequenceEqual(CollectionsMarshal.AsSpan(previousDungeonSources))) {
            if (dungeonLight!.Update(sources, preLight: cavePreLight) || rebuilt || preLightChanged) {
                changed = true;
                for (var i = 0; i < dungeonLightPixels.Length; i++) dungeonLightPixels[i] = (byte)(dungeonLight.Levels[i] * 17);
                dungeonLightImage!.SetData(currentLevel.Width, currentLevel.Height, false, Image.Format.R8, dungeonLightPixels);
                dungeonLightTexture!.Update(dungeonLightImage);
            }
            previousDungeonSources.Clear(); previousDungeonSources.AddRange(dungeonSources);
            previousDungeonSourceIds.Clear(); previousDungeonSourceIds.AddRange(dungeonSourceIds);
        }
        var material = SmoothLighting ? RefreshSmoothLighting(tick, changed, resetBlend) : dungeonLightMaterial!;
        if (rebuilt || lightingWasTown || boundLightSmooth != SmoothLighting) {
            Material = material; boundLightSmooth = SmoothLighting; lastLightOrigin = null; lastLightIsometric = null;
        }
        lightingWasTown = false;
        var isometric = nativeSceneViewport is not null;
        RefreshNativePalette(material, player.LevelId, snapshot.Tick, isometric);
        var screenOrigin = nativeSceneViewport is { } view ? new Vector2((float)view.OriginX, (float)view.OriginY) : new Vector2(OriginX, OriginY);
        var worldOffset = nativePaletteActive ? default : GlobalPosition;
        var origin = new Vector2(worldOffset.X + screenOrigin.X, worldOffset.Y + screenOrigin.Y);
        if (origin != lastLightOrigin) { material.SetShaderParameter(LightOriginParameter, origin); lastLightOrigin = origin; }
        if (lastLightIsometric != isometric) { material.SetShaderParameter(IsometricParameter, isometric); lastLightIsometric = isometric; }
    }

    partial void DisableIndexedWorld();

    private static void SetRetainedLightCell(CanvasItem canvas, int x, int y)
        => canvas.SetInstanceShaderParameter(LightCellParameter, new Vector2(x, y));

    private static void SetRetainedSpecialLighting(CanvasItem canvas, int x, int y)
    {
        SetRetainedLightCell(canvas, x, y);
        // world_renderer.cpp DrawDungeon uses ClxDrawLight for dSpecial, including raw index at light 0.
        canvas.SetInstanceShaderParameter(SpriteLightParameter, true);
    }
}
