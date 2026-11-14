using Devilution.Client.PresentationAssets;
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
        uniform vec2 native_light_size = vec2(1.0);
        uniform vec2 native_light_origin = vec2(0.0);
        uniform bool native_isometric = true;
        uniform float native_tile_size = 32.0;
        instance uniform vec2 native_light_cell = vec2(-1.0);
        instance uniform bool native_unlit = false;
        varying vec2 native_canvas_position;
        void vertex() {
            native_canvas_position = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }
        void fragment() {
            if (!native_unlit) {
                vec2 cell = native_light_cell;
                if (cell.x < 0.0) {
                    vec2 pixel = native_canvas_position - native_light_origin;
                    if (native_isometric) {
                        cell = vec2(pixel.x / 64.0 + pixel.y / 32.0, pixel.y / 32.0 - pixel.x / 64.0);
                        cell = floor(cell + vec2(0.5));
                    } else { cell = floor(pixel / native_tile_size); }
                }
                float light = 0.0;
                if (all(greaterThanEqual(cell, vec2(0.0))) && all(lessThan(cell, native_light_size))) {
                    light = texture(native_lightmap, (cell + vec2(0.5)) / native_light_size).r;
                }
                COLOR.rgb *= light;
            }
        }
        """;
    private static readonly StringName LightmapParameter = "native_lightmap", LightSizeParameter = "native_light_size",
        LightOriginParameter = "native_light_origin", LightCellParameter = "native_light_cell", UnlitParameter = "native_unlit",
        IsometricParameter = "native_isometric", TileSizeParameter = "native_tile_size";
    private readonly List<NativeLightSource> dungeonSources = new(1024), previousDungeonSources = new(1024);
    private NativeDungeonLighting? dungeonLight;
    private uint? dungeonLightLevel;
    private ShaderMaterial? dungeonLightMaterial;
    private Image? dungeonLightImage;
    private ImageTexture? dungeonLightTexture;
    private byte[] dungeonLightPixels = [];
    private Vector2? lastLightOrigin;
    private bool? lastLightIsometric;
    private bool lightingWasTown = true;

    private void RefreshDungeonLighting(PlayerSnapshot? player, double tick)
    {
        if (snapshot is null || player is null || player.LevelId is 0 or > 8 || currentLevel.Width <= 0 || currentLevel.Height <= 0) {
            if (!lightingWasTown) Material = null;
            lightingWasTown = true;
            return;
        }
        var rebuilt = dungeonLight is null || dungeonLightLevel != player.LevelId || dungeonLight.Width != currentLevel.Width || dungeonLight.Height != currentLevel.Height;
        if (rebuilt) {
            dungeonLight = new(currentLevel.Width, currentLevel.Height); dungeonLightLevel = player.LevelId;
            dungeonLightPixels = new byte[currentLevel.Width * currentLevel.Height]; previousDungeonSources.Clear();
            dungeonLightImage?.Dispose(); dungeonLightTexture?.Dispose();
            dungeonLightImage = Image.CreateFromData(currentLevel.Width, currentLevel.Height, false, Image.Format.R8, dungeonLightPixels);
            dungeonLightTexture = ImageTexture.CreateFromImage(dungeonLightImage);
            dungeonLightMaterial ??= new ShaderMaterial { Shader = new Shader { Code = DungeonLightingShader } };
            dungeonLightMaterial.SetShaderParameter(LightmapParameter, dungeonLightTexture);
            dungeonLightMaterial.SetShaderParameter(LightSizeParameter, new Vector2(currentLevel.Width, currentLevel.Height));
            dungeonLightMaterial.SetShaderParameter(TileSizeParameter, TileSize);
        }
        if (rebuilt || lightingWasTown) Material = dungeonLightMaterial;
        NativeDungeonLightSources.CollectKnown(snapshot, player.LevelId, Math.Floor(tick), dungeonSources, localVisualPosition, currentLevel.Blocked, currentLevel.Width);
        var sources = CollectionsMarshal.AsSpan(dungeonSources);
        if (rebuilt || lightingWasTown || !sources.SequenceEqual(CollectionsMarshal.AsSpan(previousDungeonSources))) {
            if (dungeonLight!.Update(sources) || rebuilt) {
                for (var i = 0; i < dungeonLightPixels.Length; i++) dungeonLightPixels[i] = NativeDungeonLighting.ShadeChannel(dungeonLight.Levels[i], 255);
                dungeonLightImage!.SetData(currentLevel.Width, currentLevel.Height, false, Image.Format.R8, dungeonLightPixels);
                dungeonLightTexture!.Update(dungeonLightImage);
            }
            previousDungeonSources.Clear(); previousDungeonSources.AddRange(dungeonSources);
        }
        lightingWasTown = false;
        var isometric = nativeSceneViewport is not null;
        var origin = GlobalPosition + (nativeSceneViewport is { } view ? new Vector2((float)view.OriginX, (float)view.OriginY) : new Vector2(OriginX, OriginY));
        if (origin != lastLightOrigin) { dungeonLightMaterial!.SetShaderParameter(LightOriginParameter, origin); lastLightOrigin = origin; }
        if (lastLightIsometric != isometric) { dungeonLightMaterial!.SetShaderParameter(IsometricParameter, isometric); lastLightIsometric = isometric; }
    }

    private static void SetRetainedLightCell(CanvasItem canvas, int x, int y)
        => canvas.SetInstanceShaderParameter(LightCellParameter, new Vector2(x, y));
}
