using Devilution.Client.Protocol;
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
        public void SetShaderParameter(StringName name, ImageTexture value) => Texture = value;
        public void SetShaderParameter(StringName name, Vector2 value)
        {
            if (name.Text == "native_light_origin") { Origin = value; OriginAssignments++; }
        }
        public void SetShaderParameter(StringName name, int value) { }
        public void SetShaderParameter(StringName name, bool value) { }
    }
    public sealed class Image : IDisposable
    {
        public enum Format { R8 }
        public int SetDataCount { get; private set; }
        public static Image CreateFromData(int width, int height, bool mipmaps, Format format, byte[] data) => new();
        public void SetData(int width, int height, bool mipmaps, Format format, byte[] data) => SetDataCount++;
        public void Dispose() { }
    }
    public sealed class ImageTexture : IDisposable
    {
        public int Updates { get; private set; }
        public static ImageTexture CreateFromImage(Image image) => new();
        public void Update(Image image) => Updates++;
        public void Dispose() { }
    }
    public partial class CanvasItem
    {
        public Vector2 LightCell { get; private set; }
        public bool Visible { get; set; } = true; // CanvasItem/Control startup visibility matches Godot.
        public bool Unlit { get; private set; }
        public int Bias { get; private set; }
        public int UniformAssignments { get; private set; }
        public void SetInstanceShaderParameter(StringName name, Vector2 value) => LightCell = value;
        public void SetInstanceShaderParameter(StringName name, bool value) { Unlit = value; UniformAssignments++; }
        public void SetInstanceShaderParameter(StringName name, int value) { Bias = value; UniformAssignments++; }
        public void QueueRedraw() { }
    }
}

namespace Devilution.Client
{
    public partial class WorldPresentation
    {
        private sealed record HeadlessLightLevel(uint Id, int Width, int Height, IReadOnlySet<int> Blocked);
        private HeadlessLightLevel currentLevel = new(0, 48, 48, new HashSet<int>());
        private AuthoritativeWorldViewport viewport;
        private const int TileSize = 32;
        private float OriginX => (float)viewport.OriginX;
        private float OriginY => (float)viewport.OriginY;
        private Vector2 GlobalPosition = new(20, 30);
        private ShaderMaterial? Material;
        private readonly NativeSceneRetentionState lightTestRetention = new();
        private readonly Dictionary<uint, RetainedActorSlot> lightTestSlots = [];
        private readonly Dictionary<uint, int> lightTestDraws = [];
        private sealed partial class RetainedSceneCanvas { internal Action DrawAction = null!; }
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
            AddNativeSceneActorCommand(retainedActors, 10, 10, 2, id, 0, 0, () => lightTestDraws[id]++, lighting: lighting);
            BindLightProbe(id);
        }
        private void BindLightProbe(uint id)
        {
            var actor = retainedActors.Values.SelectMany(value => value).Single(value => value.EntityId == id);
            lightTestDraws[id] = 0;
            lightTestSlots[id] = new RetainedActorSlot(this, actor.Cell.X, actor.Cell.Y) { Actor = actor };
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

        internal void BeginLightTest(Snapshot state, int width = 48, int height = 48)
        {
            snapshot = state;
            currentLevel = new(state.Players[0].LevelId, width, height, new HashSet<int>());
            viewport = AuthoritativeWorldViewport.Create(808, 520, width, height, 15, 15);
        }

        internal void AdvanceLightTest(NativeSceneViewport? native, ClientPresentationPosition? local = null)
        {
            nativeSceneViewport = native;
            localVisualPosition = local;
            RefreshDungeonLighting(snapshot!.Players[0], snapshot.Tick);
        }

        internal NativeSceneRefresh LightTestRetention(NativeSceneViewport view)
            => lightTestRetention.Update(currentLevel, currentLevel.Id, view, 1, snapshot!.Players[0].LightRadius);
        internal void SwitchLightTestLevel(uint level)
        {
            snapshot!.Players[0].LevelId = level;
            currentLevel = new(level, currentLevel.Width, currentLevel.Height, currentLevel.Blocked);
        }
        internal bool HasLightTestMaterial => Material is not null;
        internal int LightTestUploads => dungeonLightTexture?.Updates ?? 0;
        internal int LightTestOriginUpdates => dungeonLightMaterial?.OriginAssignments ?? 0;
        internal Vector2 LightTestOrigin => dungeonLightMaterial!.Origin;
        internal byte LightTestLevelAt(int x, int y) => dungeonLight!.At(x, y);
        internal ReadOnlySpan<byte> LightTestPixels => dungeonLightPixels;
        internal static Vector2 LightTestCell(int x, int y)
        {
            var canvas = new CanvasItem();
            SetRetainedLightCell(canvas, x, y);
            return canvas.LightCell;
        }
    }
}
