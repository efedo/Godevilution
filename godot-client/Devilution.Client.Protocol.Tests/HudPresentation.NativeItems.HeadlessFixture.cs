using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;

namespace Godot
{
    public partial class CanvasItem { public enum TextureFilterEnum { Nearest } }
    public partial class Control : CanvasItem { public enum MouseFilterEnum { Ignore, Stop } }
    public sealed class TextureRect : Control
    {
        public enum ExpandModeEnum { IgnoreSize }
        public enum StretchModeEnum { Keep }
        public int ZIndex { get; set; }
        public ExpandModeEnum ExpandMode { get; set; }
        public StretchModeEnum StretchMode { get; set; }
        public TextureFilterEnum TextureFilter { get; set; }
        public Texture2D? Texture { get; set; }
        public Vector2 Size { get; set; }
        public Vector2 Position { get; set; }
    }
    public sealed class Texture2D(int width, int height) { public Vector2 GetSize() => new(width, height); }
    public sealed class Button : Control
    {
        public string Text { get; set; } = "";
        public bool Disabled { get; set; }
        public event Action? Pressed;
        public void Press() => Pressed?.Invoke();
        public void GrabFocus() { }
    }
    public static partial class Input
    {
        public enum MouseModeEnum { Visible, Hidden, Captured, Confined, ConfinedHidden }
        public static MouseModeEnum MouseMode { get; set; }
    }
    public class HudNodeFixture { public virtual void _ExitTree() { } }
}

namespace Devilution.Client
{
    // Runtime file access/upload is outside these tests; the production binding, cache and cursor decisions run unchanged.
    internal sealed class NativeSpriteAssets
    {
        public NativeSpriteAssets(string environment, string kind) { }
        public NativeSpriteCatalog? Catalog { get; set; }
        public string? Hash { get; private set; }
        public uint Level { get; private set; }
        public string? Diagnostic => null;
        public void Bind(string? hash, uint level) { Hash = hash; Level = level; }
        public Godot.Texture2D Icon(NativeSpriteFrame region) => new(region.Width, region.Height);
    }
    public partial class HudPresentation : Godot.HudNodeFixture
    {
        private readonly Godot.Control nativePanel = new();
        private readonly Godot.Control nativeLootCanvas = new();
        private void AddChild(Godot.TextureRect child) { }
        // The headless fixture models the Debug interface; the Classic cursor has its own tests.
        private bool ClassicInterface => false;
        private ItemStateSnapshot? ObserveClassicCursor(PlayerSnapshot? player) => null;
        internal void BindHeadlessNativeIcons(NativeSpriteCatalog? catalog, string? hash, uint level)
        {
            nativeItemIcons.Catalog = catalog;
            BindNativeItemIcons(hash, level);
        }
        internal void ApplyHeadlessNativeHeld(PlayerSnapshot? player, PlayerItemReference? selected = null)
        {
            selectedItemReference = selected;
            ApplyNativeHeldItem(player);
        }
        // Inventory and belt rendering both use this production method.
        internal void ApplyHeadlessNativeCell(ItemStateSnapshot? item) => NativeCellIcon(new Godot.Button(), item);
        internal bool NativeHeldVisible => heldNativeIcon?.Visible == true;
        internal Godot.Texture2D? NativeHeldTexture => heldNativeIcon?.Texture;
    }
}
