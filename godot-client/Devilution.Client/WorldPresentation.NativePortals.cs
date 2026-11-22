using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private bool TryDrawNativePortal(PortalSnapshot portal, Vector2 anchor)
    {
        if (nativeSceneViewport is null) return false;
        if (portal.OwnerEntityId == 0) return true; // Native route stairs are already drawn by the scene.
        var resolved = nativePortalPresentation.TryResolve(nativeMissileAssets.Catalog, portal, nativeMissileAssets.Hash,
            currentLevel.Id, snapshot!.Tick, nativePlayerPresentationTick ?? snapshot.Tick, out var selection, NativeArtDepth);
        return DrawNativeOverlay(resolved, selection, anchor, NativeWorldDrawKind.Portal, portal.PortalId);
    }
    private void DrawNativeBetrayerPortal(WarpTriggerSnapshot warp)
    {
        var anchor = PositionFor(warp.WarpId, warp.TriggerX, warp.TriggerY);
        var tick = snapshot!.Tick;
        var resolved = nativePortalPresentation.TryResolveBetrayer(nativeMissileAssets.Catalog, warp,
            nativeMissileAssets.Hash, NativeArtDepth, tick, nativePlayerPresentationTick ?? tick, out var selection);
        if (DrawNativeOverlay(resolved, selection, anchor, NativeWorldDrawKind.Portal, warp.WarpId)) return;
        RecordWorldDraw(NativeWorldDrawKind.Portal, anchor, false, warp.WarpId, new Rect2(anchor - new Vector2(15, 15), new Vector2(30, 30)));
        DrawArc(anchor, 13, 0, Mathf.Tau, 24, Colors.IndianRed, 3);
    }

    private void DrawNativePlayerStatus(PlayerSnapshot player, Vector2 anchor)
    {
        var viewer = snapshot!.Players[0];
        var cell = NativeSceneActorPlacement.PlayerCell(player);
        var light = lightingWasTown ? (byte)0 : dungeonLight?.At(cell.X, cell.Y) ?? 0;
        var infra = !nativePaletteActive && NativePlayerStatusPresentation.UseInfravision(player.EntityId == viewer.EntityId,
            NativeActorLighting.ViewerInfravision(viewer), light);
        if (player.ManaShieldActive) DrawStatus(false);
        if (player.ReflectCharges > 0) DrawStatus(true);
        void DrawStatus(bool reflect) {
            var resolved = NativePlayerStatusPresentation.TryResolve(nativeMissileAssets.Catalog, reflect,
                nativeMissileAssets.Hash, NativeArtDepth, out var selection, infra);
            var position = anchor + new Vector2(0, reflect ? NativePlayerStatusPresentation.ReflectVerticalOffset : 0);
            if (DrawNativeOverlay(resolved, selection, position, NativeWorldDrawKind.PlayerStatus, player.EntityId)) return;
            // Missing art remains a visible fallback, and the continuous native-world evidence refuses it.
            var radius = reflect ? 21 : 18;
            RecordWorldDraw(NativeWorldDrawKind.PlayerStatus, position, false, player.EntityId, new Rect2(position - Vector2.One * radius, Vector2.One * radius * 2));
            DrawArc(position, reflect ? 20 : 17, 0, Mathf.Tau, 32, new Color(reflect ? "d4a5ff" : "6fffe9"), 2);
        }
    }
    private bool DrawNativeOverlay(bool resolved, NativeSpriteSelection selection, Vector2 anchor, NativeWorldDrawKind kind, uint entity)
    {
        var native = resolved && nativeMissileAssets.TryTexture(selection.Region.AtlasId, out _);
        if (!native || !nativeMissileAssets.TryTexture(selection.Region.AtlasId, out var texture)) return false;
        var f = selection.Region;
        RecordWorldDraw(kind, anchor, true, entity, new Rect2(anchor.X + f.AnchorX, anchor.Y + f.AnchorY, f.Width, f.Height));
        DrawTextureRectRegion(texture, new Rect2(anchor.X + f.AnchorX, anchor.Y + f.AnchorY, f.Width, f.Height), new Rect2(f.X, f.Y, f.Width, f.Height));
        return true;
    }
}
