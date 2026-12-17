using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly NativeMonsterAssets nativeMonsterAssets = new();
    private readonly NativeMonsterPresentation nativeMonsterPresentation = new();
    private readonly List<NativeMonsterDrawObservation> nativeMonsterDraws = [];
    private (string? Hash, uint Level)? nativeMonsterBinding;
    internal NativeMonsterPackObservation ObserveNativeMonsterPack() => nativeMonsterAssets.ObservePack();
    internal IReadOnlyList<NativeMonsterDrawObservation> ObserveNativeMonsterDrawing() => nativeMonsterDraws.ToArray();
    // Only the synchronous frame sampler borrows this list; independent acceptance observations keep their copies.
    internal IReadOnlyList<NativeMonsterDrawObservation> BorrowNativeMonsterDrawing() => nativeMonsterDraws;

    private void BindNativeMonsterArt(string? hash, uint level)
    {
        if (nativeMonsterBinding == (hash, level)) return;
        nativeMonsterBinding = (hash, level);
        nativeMonsterAssets.Bind(hash, level); nativeMonsterPresentation.Reset(); nativeMonsterDraws.Clear();
    }
    private bool TryDrawNativeMonster(MonsterSnapshot state, Vector2 anchor)
    {
        if (NativeMonsterPresentation.IsStoneCorpse(state)) return TryDrawNativeStoneCorpse(state.EntityId, anchor);
        var success = nativeMonsterPresentation.TryResolve(nativeMonsterAssets.Catalog, state, nativeMonsterBinding?.Hash,
            currentLevel.Id, snapshot!.Tick, nativePlayerPresentationTick ?? snapshot.Tick, out var selection, out var diagnostic,
            drawingInfraredActor, currentLevel.NativeRenderDepth);
        return DrawNativeMonsterSelection(success, selection, anchor, state.EntityId, state.HasNativeMonsterType ? state.NativeMonsterType : null,
            state.HasNativeUniqueType ? state.NativeUniqueType : null, corpse: false, state.Petrified, diagnostic);
    }
    private bool TryDrawNativeMonsterCorpse(CorpseSnapshot state, Vector2 anchor)
    {
        if (state.NativeStoneShatter) return TryDrawNativeStoneCorpse(state.EntityId, anchor,
            state.NativeShatter is { } shatter ? (int)shatter.Frame : 11);
        var success = NativeMonsterPresentation.TryResolveCorpse(nativeMonsterAssets.Catalog, state, nativeMonsterBinding?.Hash,
            currentLevel.Id, snapshot!.Tick, nativePlayerPresentationTick ?? snapshot.Tick, out var selection, out var diagnostic,
            currentLevel.NativeRenderDepth);
        return DrawNativeMonsterSelection(success, selection, anchor, state.EntityId, state.HasNativeMonsterType ? state.NativeMonsterType : null,
            state.HasNativeUniqueType ? state.NativeUniqueType : null, corpse: true, petrified: false, diagnostic);
    }
    private bool TryDrawNativeStoneCorpse(uint entity, Vector2 anchor, int frame = 11)
    {
        var resolved = NativeMissilePresentation.TryResolveStoneCorpse(nativeMissileAssets.Catalog,
            nativeMissileAssets.Hash, NativeArtDepth, out var selection, frame);
        return DrawNativeOverlay(resolved, selection, anchor, NativeWorldDrawKind.Corpse, entity);
    }
    private bool DrawNativeMonsterSelection(bool resolved, NativeMonsterSelection selection, Vector2 anchor, uint entity,
        uint? type, uint? unique, bool corpse, bool petrified, string diagnostic)
    {
        string? atlasPath = null;
        Texture2D texture = null!;
        var native = resolved && nativeMonsterAssets.TryGetTexture(selection.AtlasId, out texture);
        if (native) {
            var bounds = NativeMonsterPresentation.Place(anchor.X, anchor.Y, selection);
            var region = selection.Region;
            RecordWorldDraw(corpse ? NativeWorldDrawKind.Corpse : NativeWorldDrawKind.Monster, anchor, true, entity,
                new Rect2((float)bounds.X, (float)bounds.Y, bounds.Width, bounds.Height));
            if (!corpse) NoteNativeHoverSprite(NativeHoverKind.Monster, entity, texture!,
                new Rect2((float)bounds.X, (float)bounds.Y, bounds.Width, bounds.Height), new Rect2(region.X, region.Y, region.Width, region.Height));
            DrawTextureRectRegion(texture!, new Rect2((float)bounds.X, (float)bounds.Y, bounds.Width, bounds.Height),
                new Rect2(region.X, region.Y, region.Width, region.Height), petrified && !drawingInfraredActor && !selection.Clip.Key.Petrified ? new Color("aeb7c4") : Colors.White);
            nativeMonsterAssets.Catalog!.TryGetAtlas(selection.AtlasId, out var atlas); atlasPath = atlas.Path;
        }
        var size = nativeSceneViewport is { } viewport ? new Vector2(viewport.ViewportWidth, viewport.ViewportHeight) : GetViewportRect().Size;
        if (recordDrawDiagnostics) nativeMonsterDraws.Add(new(snapshot!.Tick, entity, currentLevel.Id, type, unique,
            resolved ? selection.Graphic : MonsterGraphic.Unspecified, resolved ? selection.Direction : 0, resolved ? selection.Frame : 0,
            corpse, native, !native, atlasPath, new Rect2(Vector2.Zero, size).HasPoint(anchor),
            native ? null : string.IsNullOrEmpty(diagnostic) ? nativeMonsterAssets.ObservePack().Diagnostic : diagnostic));
        return native;
    }
}
