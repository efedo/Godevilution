using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;
using System.Runtime.InteropServices;

namespace Devilution.Client;

public partial class WorldPresentation
{
    // Smooth mode retains spatial and temporal interpolation of the light level.
    private const string SmoothDungeonLightingShader = """
        shader_type canvas_item;
        uniform sampler2D native_lightmap : filter_nearest, repeat_disable;
        uniform sampler2D native_light_previous : filter_nearest, repeat_disable;
        uniform sampler2D native_light_walls : filter_nearest, repeat_disable;
        uniform sampler2D native_light_luminance : filter_nearest, repeat_disable;
        uniform float native_light_blend = 1.0;
        uniform vec2 native_light_size = vec2(1.0);
        uniform vec2 native_light_origin = vec2(0.0);
        uniform bool native_isometric = true;
        uniform float native_tile_size = 32.0;
        instance uniform vec2 native_light_cell = vec2(-1.0);
        instance uniform bool native_unlit = false;
        instance uniform int native_light_bias = 0;
        instance uniform vec2 native_light_position = vec2(0.0);
        instance uniform bool native_light_actor = false;
        varying vec2 native_canvas_position;
        """ + "\n" + NativePaletteShader + "\n" + NativeTransparencyShader + "\n" + """
        bool inside_light(vec2 cell) {
            return all(greaterThanEqual(cell, vec2(0.0))) && all(lessThan(cell, native_light_size));
        }
        bool wall(vec2 cell) {
            if (!inside_light(cell)) { return true; }
            return texture(native_light_walls, (cell + vec2(0.5)) / native_light_size).r > 0.5;
        }
        float cell_light(vec2 cell) {
            if (!inside_light(cell)) { return 15.0; }
            vec2 uv = (cell + vec2(0.5)) / native_light_size;
            float current = floor(texture(native_lightmap, uv).r * 15.0 + 0.5);
            if (native_light_blend >= 1.0) { return current; }
            return mix(texture(native_light_previous, uv).r, current, native_light_blend);
        }
        vec2 tap_light(vec2 cell, bool blocked, float weight) {
            if (!inside_light(cell)) { return vec2(15.0 * weight, weight); }
            if (blocked) { return vec2(0.0); }
            return vec2(cell_light(cell) * weight, weight);
        }
        float smooth_light(vec2 point) {
            vec2 reference = floor(point + vec2(0.5));
            if (!inside_light(reference)) { return 15.0; }
            float fallback = cell_light(reference);
            // Ignore wall taps; do not mix disconnected diagonal rooms. Wall surfaces keep their owner.
            if (wall(reference)) { return fallback; }
            vec2 base = floor(point);
            vec2 fraction = fract(point);
            bool wa = wall(base);
            bool wb = wall(base + vec2(1.0, 0.0));
            bool wc = wall(base + vec2(0.0, 1.0));
            bool wd = wall(base + vec2(1.0));
            if ((!wa && !wd && wb && wc) || (!wb && !wc && wa && wd)) { return fallback; }
            vec2 a = tap_light(base, wa, (1.0 - fraction.x) * (1.0 - fraction.y));
            vec2 b = tap_light(base + vec2(1.0, 0.0), wb, fraction.x * (1.0 - fraction.y));
            vec2 c = tap_light(base + vec2(0.0, 1.0), wc, (1.0 - fraction.x) * fraction.y);
            vec2 d = tap_light(base + vec2(1.0), wd, fraction.x * fraction.y);
            vec2 sum = a + b + c + d;
            return sum.x / max(sum.y, 0.00001);
        }
        void vertex() {
            native_draw_modulate = COLOR;
            native_canvas_position = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }
        void fragment() {
            float level = 0.0;
            if (!native_unlit) {
                vec2 point = native_light_position;
                if (!native_light_actor) {
                    if (native_light_cell.x >= 0.0 && wall(native_light_cell)) { point = native_light_cell; }
                    else {
                        vec2 pixel = native_canvas_position - native_light_origin;
                        if (native_isometric) { point = vec2(pixel.x / 64.0 + pixel.y / 32.0, pixel.y / 32.0 - pixel.x / 64.0); }
                        else { point = pixel / native_tile_size - vec2(0.5); }
                    }
                }
                level = clamp(smooth_light(point) + float(native_light_bias), 0.0, 15.0);
            }
            COLOR.rgb = native_palette_color(COLOR.rgb, texture(SPECULAR_SHININESS_TEXTURE, UV).rg, level);
            native_blend_wall(COLOR);
        }
        """;

    private static readonly StringName PreviousLightParameter = "native_light_previous", LightWallsParameter = "native_light_walls",
        LightBlendParameter = "native_light_blend", LightPositionParameter = "native_light_position", LightActorParameter = "native_light_actor";
    private ShaderMaterial? smoothLightMaterial;
    private Image? smoothPreviousImage, smoothWallsImage;
    private ImageTexture? smoothPreviousTexture, smoothWallsTexture, smoothBoundTarget;
    private NativeLightmapTransition? smoothLightTransition;
    private byte[] smoothPreviousPixels = [], smoothWallPixels = [], smoothWallScratch = [];
    private IReadOnlySet<int>? smoothPreviousSolids;
    private IReadOnlyList<int>? smoothPreviousVision;
    private bool smoothNeedsReset = true;
    private float? lastLightBlend;
    private float lightBlend = 1;
    private bool? boundLightSmooth;

    private readonly record struct LightPlayerPose(uint Entity, uint Level, int X, int Y, int FutureX, int FutureY,
        bool Walking, bool Alive, PlayerActionKind Action, ulong Started);
    private LightPlayerPose? lightPlayerPose;

    // A raw-tile correction is discontinuous even when prediction had already reached its destination.
    // Only a known previous walk may complete onto its reserved tile without resetting the lightmap.
    private bool ObserveLightPlayerSnap(PlayerSnapshot player)
    {
        var future = AuthoritativePlayerPositionProjection.Resolve(player);
        var action = player.CurrentAction;
        var current = new LightPlayerPose(player.EntityId, player.LevelId, player.PositionX, player.PositionY,
            future.X, future.Y, action?.Kind == PlayerActionKind.Move, player.Life > 0,
            action?.Kind ?? PlayerActionKind.Unspecified, action?.StartedAtTick ?? 0);
        var reset = false;
        if (lightPlayerPose is { } previous) {
            var moved = current.X != previous.X || current.Y != previous.Y;
            var transition = current.Action is PlayerActionKind.LevelTransition or PlayerActionKind.RestartTown
                || previous.Action is PlayerActionKind.LevelTransition or PlayerActionKind.RestartTown;
            reset = current.Entity != previous.Entity || current.Level != previous.Level || previous.Alive && !current.Alive
                || transition && (current.Action != previous.Action || current.Started != previous.Started || moved)
                || moved && (!previous.Walking || current.X != previous.FutureX || current.Y != previous.FutureY);
        }
        lightPlayerPose = current;
        return reset;
    }

    private void ResetSmoothLightingEpoch()
    {
        smoothNeedsReset = true;
        lightPlayerPose = null;
        ResetNativePaletteEpoch();
    }

    public bool SmoothLighting { get; private set; }
    public void SetSmoothLighting(bool enabled)
    {
        if (SmoothLighting == enabled) return;
        SmoothLighting = enabled; smoothNeedsReset = true;
    }

    private ShaderMaterial RefreshSmoothLighting(double tick, bool changed, bool reset)
    {
        if (!ReferenceEquals(smoothBoundTarget, dungeonLightTexture)) {
            smoothLightTransition = new(dungeonLightPixels.Length);
            smoothPreviousPixels = new byte[dungeonLightPixels.Length * sizeof(float)];
            smoothWallPixels = new byte[dungeonLightPixels.Length]; smoothWallScratch = new byte[dungeonLightPixels.Length];
            smoothPreviousImage?.Dispose(); smoothPreviousTexture?.Dispose(); smoothWallsImage?.Dispose(); smoothWallsTexture?.Dispose();
            smoothPreviousImage = Image.CreateFromData(currentLevel.Width, currentLevel.Height, false, Image.Format.Rf, smoothPreviousPixels);
            smoothPreviousTexture = ImageTexture.CreateFromImage(smoothPreviousImage);
            smoothWallsImage = Image.CreateFromData(currentLevel.Width, currentLevel.Height, false, Image.Format.R8, smoothWallPixels);
            smoothWallsTexture = ImageTexture.CreateFromImage(smoothWallsImage);
            smoothLightMaterial ??= new ShaderMaterial { Shader = new Shader { Code = SmoothDungeonLightingShader } };
            smoothLightMaterial.SetShaderParameter(LightmapParameter, dungeonLightTexture!);
            smoothLightMaterial.SetShaderParameter(LightLuminanceParameter, dungeonLightLuminance!);
            smoothLightMaterial.SetShaderParameter(PreviousLightParameter, smoothPreviousTexture);
            smoothLightMaterial.SetShaderParameter(LightWallsParameter, smoothWallsTexture);
            smoothLightMaterial.SetShaderParameter(LightSizeParameter, new Vector2(currentLevel.Width, currentLevel.Height));
            smoothLightMaterial.SetShaderParameter(TileSizeParameter, TileSize);
            smoothBoundTarget = dungeonLightTexture; smoothNeedsReset = true; smoothPreviousSolids = null; smoothPreviousVision = null;
        }
        RefreshSmoothWallMask();
        var upload = false;
        if (reset || smoothNeedsReset) {
            smoothLightTransition!.Reset(dungeonLight!.Levels, tick); upload = true; smoothNeedsReset = false;
        } else if (changed) { smoothLightTransition!.Retarget(dungeonLight!.Levels, tick); upload = true; }
        else upload = smoothLightTransition!.Advance(tick);
        if (upload) {
            MemoryMarshal.AsBytes(smoothLightTransition!.Previous).CopyTo(smoothPreviousPixels);
            smoothPreviousImage!.SetData(currentLevel.Width, currentLevel.Height, false, Image.Format.Rf, smoothPreviousPixels);
            smoothPreviousTexture!.Update(smoothPreviousImage);
        }
        lightBlend = smoothLightTransition!.Progress(tick);
        if (lastLightBlend != lightBlend) { smoothLightMaterial!.SetShaderParameter(LightBlendParameter, lightBlend); lastLightBlend = lightBlend; }
        return smoothLightMaterial!;
    }

    private void RefreshSmoothWallMask()
    {
        IReadOnlyList<int>? vision = null;
        for (var i = 0; i < snapshot!.LevelGeometry.Count; i++)
            if (snapshot.LevelGeometry[i].LevelId == currentLevel.Id) { vision = snapshot.LevelGeometry[i].NativeVisionBlockedCells; break; }
        if (ReferenceEquals(smoothPreviousSolids, currentLevel.Blocked) && ReferenceEquals(smoothPreviousVision, vision)) return;
        smoothWallScratch.AsSpan().Clear();
        // Indexing avoids boxing an IReadOnlySet enumerator when an admitted geometry body changes.
        for (var cell = 0; cell < smoothWallScratch.Length; cell++)
            if (currentLevel.Blocked.Contains(cell)) smoothWallScratch[cell] = 255;
        if (vision is not null) for (var i = 0; i < vision.Count; i++)
            if ((uint)vision[i] < smoothWallScratch.Length) smoothWallScratch[vision[i]] = 255;
        if (!smoothWallScratch.AsSpan().SequenceEqual(smoothWallPixels)) {
            smoothWallScratch.CopyTo(smoothWallPixels, 0);
            smoothWallsImage!.SetData(currentLevel.Width, currentLevel.Height, false, Image.Format.R8, smoothWallPixels);
            smoothWallsTexture!.Update(smoothWallsImage);
        }
        smoothPreviousSolids = currentLevel.Blocked; smoothPreviousVision = vision;
    }

    private float SmoothActorLevel(NativeSceneActorCommand actor)
        => smoothLightTransition is null ? 15 : NativeSmoothLighting.Sample(smoothLightTransition.Target,
            smoothLightTransition.Previous, smoothWallPixels, currentLevel.Width, currentLevel.Height,
            actor.Position.X, actor.Position.Y, lightBlend);

    private NativeActorShade ResolveActorShade(NativeSceneActorCommand actor, byte nativeLight)
        => SmoothLighting && !lightingWasTown ? actor.Lighting.Resolve(SmoothActorLevel(actor)) : actor.Lighting.Resolve(nativeLight);
}
