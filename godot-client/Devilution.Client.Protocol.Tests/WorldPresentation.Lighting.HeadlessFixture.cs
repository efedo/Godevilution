using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

// Only the GPU resource boundary is stubbed. Tests execute the linked production light collection,
// dLight update, texture invalidation, material switching and camera/anchor projection without Godot.
namespace Godot
{
    public readonly record struct StringName(string Text)
    {
        public static implicit operator StringName(string value) => new(value);
    }
    public sealed class Shader { public string Code { get; set; } = ""; }
    public sealed class ShaderMaterial
    {
        public Shader? Shader { get; set; }
        public Vector2 Origin { get; private set; }
        public int OriginAssignments { get; private set; }
        public ImageTexture? Texture { get; private set; }
        public ImageTexture? CurrentMap { get; private set; }
        public ImageTexture? PreviousMap { get; private set; }
        public ImageTexture? WallsMap { get; private set; }
        public ImageTexture? LuminanceMap { get; private set; }
        public float Blend { get; private set; } = 1;
        public bool IndexedPalette { get; private set; }
        public ImageTexture? PaletteLookup { get; private set; }
        public ImageTexture? BlendLookup { get; private set; }
        public bool CycleBlend { get; private set; }
        public int PalettePhase { get; private set; }
        public int BlendAssignments { get; private set; }
        public void SetShaderParameter(StringName name, ImageTexture value) {
            Texture = value;
            if (name.Text == "native_palette_lookup") PaletteLookup = value;
            if (name.Text == "native_blend_lookup") BlendLookup = value;
            if (name.Text == "native_lightmap") CurrentMap = value;
            if (name.Text == "native_light_previous") PreviousMap = value;
            if (name.Text == "native_light_walls") WallsMap = value;
            if (name.Text == "native_light_luminance") LuminanceMap = value;
        }
        public void SetShaderParameter(StringName name, float value) { Blend = value; BlendAssignments++; }
        public void SetShaderParameter(StringName name, Vector2 value)
        {
            if (name.Text == "native_light_origin") { Origin = value; OriginAssignments++; }
        }
        public void SetShaderParameter(StringName name, int value) { if (name.Text == "native_palette_phase") PalettePhase = value; }
        public void SetShaderParameter(StringName name, bool value)
        {
            if (name.Text == "native_indexed_palette") IndexedPalette = value;
            if (name.Text == "native_cycle_blend") CycleBlend = value;
        }
    }
    public sealed class Image : IDisposable
    {
        public enum Format { R8, Rf, Rgb8, Rgba8 }
        public int SetDataCount { get; private set; }
        public byte[] InitialData { get; private set; } = [];
        public static Image CreateFromData(int width, int height, bool mipmaps, Format format, byte[] data) => new() { InitialData = (byte[])data.Clone() };
        public void SetData(int width, int height, bool mipmaps, Format format, byte[] data) => SetDataCount++;
        public void Dispose() { }
    }
    public sealed class ImageTexture : IDisposable
    {
        public int Updates { get; private set; }
        public byte[] InitialData { get; private set; } = [];
        public static ImageTexture CreateFromImage(Image image) => new() { InitialData = image.InitialData };
        public void Update(Image image) { InitialData = image.InitialData; Updates++; }
        public void Dispose() { }
    }
    public partial class CanvasItem : Node
    {
        public Vector2 LightCell { get; private set; }
        public Vector2 LightPosition { get; private set; }
        public bool Visible { get; set; } = true; // CanvasItem/Control startup visibility matches Godot.
        public bool Unlit { get; private set; }
        public bool LightActor { get; private set; }
        public bool NativeSprite { get; private set; }
        public int Bias { get; private set; }
        public int UniformAssignments { get; private set; }
        public void SetInstanceShaderParameter(StringName name, Vector2 value) {
            if (name.Text == "native_light_position") LightPosition = value;
            else LightCell = value;
        }
        public void SetInstanceShaderParameter(StringName name, bool value) {
            if (name.Text == "native_light_actor") LightActor = value;
            else if (name.Text == "native_unlit") Unlit = value;
            else if (name.Text == "native_sprite") { NativeSprite = value; return; }
            else if (name.Text != "native_infravision") return;
            UniformAssignments++;
        }
        public void SetInstanceShaderParameter(StringName name, int value) { Bias = value; UniformAssignments++; }
        public int RedrawRequests { get; private set; }
        public void QueueRedraw() { RedrawRequests++; }
    }
}

namespace Devilution.Client
{
    internal sealed class NativeUiAssets
    {
        internal NativeUiCatalog? Catalog { get; init; }
    }

    public partial class WorldPresentation
    {
        private sealed record HeadlessLightLevel(uint Id, int Width, int Height, IReadOnlySet<int> Blocked) { internal IReadOnlyList<uint> NativePieceLayer { get; init; } = []; internal IReadOnlyList<uint> NativeMegaTileLayer => NativePieceLayer; internal int? NativePaletteVariant { get; init; } internal uint? NativeRenderDepth { get; init; } }
        internal void ProvideTestPalettes(NativeUiCatalog catalog) => nativePaletteAssets = new() { Catalog = catalog };
        internal ImageTexture? PaletteTexture => Material?.PaletteLookup;
        internal (bool Active, int Phase, int Lookups) PaletteBinding => (Material!.IndexedPalette, Material.PalettePhase, Material.PaletteLookup?.InitialData.Length ?? 0);
        private HeadlessLightLevel currentLevel = new(0, 48, 48, new HashSet<int>());
        private AuthoritativeWorldViewport viewport;
        private const int TileSize = 32;
        private readonly NativeSceneVisibility nativeVisibility = new();
        private float OriginX => (float)viewport.OriginX;
        private float OriginY => (float)viewport.OriginY;
        private Vector2 GlobalPosition = new(20, 30);
        private ShaderMaterial? Material;
        private readonly NativeSceneRetentionState lightTestRetention = new();
        private readonly Dictionary<uint, RetainedActorSlot> lightTestSlots = [];
        private readonly Dictionary<uint, int> lightTestDraws = [];
        private sealed partial class RetainedSceneCanvas
        {
            internal Action DrawAction = null!;
            internal bool ShowBehindParent { get; set; }
            internal bool UseParentMaterial { get; set; } = true;
            internal RetainedSceneCanvas? Child { get; private set; }
            internal void AddChild(RetainedSceneCanvas child) => Child = child;
        }
        private uint? lightOutlineEntity;
        private bool ShowsNativeLootOutline(WorldItemSnapshot item) => item.EntityId == lightOutlineEntity;
        private static void DrawNativeLootOutline(WorldItemSnapshot item) { }
        private static void DrawNativeHoverOutline() { }
        private static bool ShowsNativeHoverOutline(NativeHoverKind kind, uint id) => false;
        internal void SelectLightItemOutline(uint? entity) => lightOutlineEntity = entity;
        internal (bool Visible, bool Behind, bool InheritsPalette)? LightItemOutline(uint entity)
            => lightTestSlots[entity].Canvas.Child is { } child ? (child.Visible, child.ShowBehindParent, child.UseParentMaterial) : null;
        private RetainedSceneCanvas NewRetainedCanvas(Action draw) => new() { DrawAction = draw };
        private static bool ActorVisible(NativeSceneActorCommand actor) => actor.Visible?.Invoke() ?? true;

        internal void AddLightPlayerProbe(PlayerSnapshot player)
        {
            AddNativePlayerActor(retainedActors, player, () => lightTestDraws[player.EntityId]++);
            BindLightProbe(player.EntityId);
        }
        internal void AddLightMonsterProbe(MonsterSnapshot monster)
        {
            AddNativeMonsterActor(retainedActors, monster, () => lightTestDraws[monster.EntityId]++);
            BindLightProbe(monster.EntityId);
        }
        internal void AddLightItemProbe(WorldItemSnapshot item)
        {
            AddNativeItemActor(retainedActors, item, () => lightTestDraws[item.EntityId]++);
            BindLightProbe(item.EntityId);
        }
        internal void AddLightMissileProbe(ProjectileSnapshot missile)
        {
            AddNativeProjectileActor(retainedActors, missile, () => lightTestDraws[missile.EntityId]++);
            BindLightProbe(missile.EntityId);
        }
        internal void AddLightProbe(uint id, Devilution.Client.PresentationAssets.NativeActorLighting lighting)
        {
            AddNativeSceneActorCommand(retainedActors, 10, 10, NativeSceneActorPhase.Item, id, () => lightTestDraws[id]++, lighting: lighting);
            BindLightProbe(id);
        }
        private void BindLightProbe(uint id)
        {
            var actor = retainedActors.Values.SelectMany(value => value).Single(value => value.EntityId == id);
            lightTestDraws[id] = 0;
            lightTestSlots[id] = new RetainedActorSlot(this, actor.Cell.X, actor.Cell.Y) { Actor = actor };
            BindRetainedActorPositions();
        }
        internal void RebindLightProbe(uint slotId, uint actorId) => lightTestSlots[slotId].Actor = lightTestSlots[actorId].Actor;
        internal void AdvanceLightProbes(byte light)
        {
            foreach (var slot in lightTestSlots.Values)
                if (slot.Refresh(light)) slot.Canvas.DrawAction();
        }
        internal (bool FullBright, int Bias, bool Visible, int Uniforms, int Draws) LightProbe(uint id)
        {
            var slot = lightTestSlots[id];
            return (slot.Canvas.Unlit, slot.Canvas.Bias, slot.Canvas.Visible, slot.Canvas.UniformAssignments, lightTestDraws[id]);
        }

        internal void BeginLightTest(Snapshot state, int width = 48, int height = 48, IReadOnlyList<uint>? pieces = null,
            int? paletteVariant = null, uint? renderDepth = null)
        {
            ResetSmoothLightingEpoch();
            snapshot = state;
            currentLevel = new(state.Players[0].LevelId, width, height, new HashSet<int>()) {
                NativePieceLayer = pieces ?? [], NativePaletteVariant = paletteVariant, NativeRenderDepth = renderDepth,
            };
            viewport = AuthoritativeWorldViewport.Create(808, 520, width, height, 15, 15);
        }

        internal void AdvanceLightTest(NativeSceneViewport? native, ClientPresentationPosition? local = null, double? tick = null)
        {
            nativeSceneViewport = native;
            localVisualPosition = local;
            nativePlayerPresentationTick = tick ?? snapshot!.Tick;
            RefreshDungeonLighting(snapshot!.Players[0], tick ?? snapshot.Tick);
        }

        internal NativeSceneRefresh LightTestRetention(NativeSceneViewport view)
            => lightTestRetention.Update(currentLevel, currentLevel.Id, view, 1, snapshot!.Players[0].LightRadius);
        internal void SwitchLightTestLevel(uint level)
        {
            snapshot!.Players[0].LevelId = level;
            currentLevel = new(level, currentLevel.Width, currentLevel.Height, currentLevel.Blocked);
        }
        internal void SetLightTestSolids(params int[] blocked)
            => currentLevel = currentLevel with { Blocked = new HashSet<int>(blocked) };
        internal void SetLightTestPaletteVariant(int variant)
            => currentLevel = currentLevel with { NativePaletteVariant = variant };
        internal (bool Previous, bool Walls) LightTestSmoothTexturesBound => (Material?.PreviousMap is not null, Material?.WallsMap is not null);
        internal string LightTestActiveShader => Material?.Shader?.Code ?? "";
        internal float LightTestBlend => Material!.Blend;
        internal (bool Current, bool Previous, bool Walls) LightTestBindings
            => (ReferenceEquals(Material?.CurrentMap, dungeonLightTexture), ReferenceEquals(Material?.PreviousMap, smoothPreviousTexture), ReferenceEquals(Material?.WallsMap, smoothWallsTexture));
        internal int LightTestPreviousUploads => smoothPreviousTexture?.Updates ?? 0;
        internal int LightTestWallUploads => smoothWallsTexture?.Updates ?? 0;
        internal float LightTestSample(double x, double y) => NativeSmoothLighting.Sample(smoothLightTransition!.Target,
            smoothLightTransition.Previous, smoothWallPixels, currentLevel.Width, currentLevel.Height, x, y, lightBlend);
        internal ReadOnlySpan<byte> LightTestWalls => smoothWallPixels;
        internal ReadOnlySpan<float> LightTestPrevious => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(smoothPreviousPixels);
        internal void SetLightProbePresentedPosition(uint id, ClientPresentationPosition position) {
            var anchor = nativeSceneViewport!.Value.CellBottomAnchor(position.X, position.Y);
            displayedPositions[id] = new Vector2((float)anchor.X, (float)anchor.Y);
        }
        internal void AddLightProbeAt(uint id, NativeActorLighting lighting, int x, int y) {
            AddNativeSceneActorCommand(retainedActors, x, y, NativeSceneActorPhase.Item, id, () => lightTestDraws[id]++, lighting: lighting);
            BindLightProbe(id);
        }
        internal bool LightProbeIsActor(uint id) => lightTestSlots[id].Canvas.LightActor;
        internal Vector2 LightProbePosition(uint id) => lightTestSlots[id].Canvas.LightPosition;
        internal float LightProbeLevel(uint id) => SmoothActorLevel(lightTestSlots[id].Actor!);
        internal void RefreshLightProbePositions() => RefreshRetainedActorPositions(nativeSceneViewport!.Value);
        internal bool HasLightTestMaterial => Material is not null;
        internal int LightTestUploads => dungeonLightTexture?.Updates ?? 0;
        internal int LightTestOriginUpdates => Material?.OriginAssignments ?? 0;
        internal Vector2 LightTestOrigin => Material!.Origin;
        internal byte LightTestLevelAt(int x, int y) => dungeonLight!.At(x, y);
        internal ReadOnlySpan<byte> LightTestPixels => dungeonLightPixels;
        internal ReadOnlySpan<byte> LightTestLuminance => Material!.LuminanceMap!.InitialData;

        // One opaque texel through the actual lookup textures and production canvas binding.
        internal (byte R, byte G, byte B) RenderLightTestPixel(byte source, int light, bool special, byte? destination = null)
        {
            var material = Material!;
            var canvas = new CanvasItem();
            if (special) SetRetainedSpecialLighting(canvas, 20, 20);
            else SetRetainedLightCell(canvas, 20, 20);
            var row = light == 0 && canvas.NativeSprite ? NativeWorldPalette.FullBrightRow : light;
            var phase = material.PalettePhase;
            var pixels = material.PaletteLookup!.InitialData;
            var offset = ((phase * NativeWorldPalette.RowsPerPhase + row) * 256 + source) * 4;
            if (destination is { } behind) {
                var fullBright = (phase * NativeWorldPalette.RowsPerPhase + NativeWorldPalette.FullBrightRow) * 256 * 4;
                if (material.BlendLookup is not { } blend || !material.Shader!.Code.Contains("#define NATIVE_INDEXED_SURFACE", StringComparison.Ordinal)) {
                    var background = fullBright + behind * 4;
                    return ((byte)((pixels[offset] + pixels[background]) / 2), (byte)((pixels[offset + 1] + pixels[background + 1]) / 2),
                        (byte)((pixels[offset + 2] + pixels[background + 2]) / 2));
                }
                var family = material.CycleBlend ? NativeSceneLocation.Caves : NativeSceneLocation.Cathedral;
                var result = NativeWallPaletteBlend.Resolve(blend.InitialData, family, pixels[offset + 3], behind, phase);
                offset = fullBright + result * 4;
            }
            return (pixels[offset], pixels[offset + 1], pixels[offset + 2]);
        }
        internal static Vector2 LightTestCell(int x, int y)
        {
            var canvas = new CanvasItem();
            SetRetainedLightCell(canvas, x, y);
            return canvas.LightCell;
        }
    }
}
