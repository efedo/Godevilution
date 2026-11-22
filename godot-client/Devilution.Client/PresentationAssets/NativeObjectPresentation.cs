using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Resolves server-authored interaction poses and native ambient animation on dungeon floors; this type owns no animation clock. */
public static class NativeObjectPresentation
{
    /** Ambient sprites use native metadata and the presentation clock; operation poses are never interpolated. */
    public static bool TryResolve(NativeObjectCatalog? catalog, ObjectSnapshot? state, string? contentManifestHash,
        uint currentLevelId, ulong snapshotTick, double presentationTick, NativeObjectAnimationClock animation,
        out NativeObjectFrame? frame, out string diagnostic, uint? setLevelRenderDepth = null)
    {
        if (!TryResolve(catalog, state, contentManifestHash, currentLevelId, out frame, out diagnostic, setLevelRenderDepth)) return false;
        if (!Devilution.Protocol.AuthoritativeObjectAnimationState.IsValid(state!.NativeAnimation)) {
            diagnostic = "Native object animation cursor is outside its frame/counter bounds."; return false;
        }
        catalog!.TryGetObject(state.NativeObjectId, out var definition);
        if (state.NativeAnimation is { } cursor && (!catalog.TryGetSprite(definition.SpriteId, out var sprite) || cursor.Length > sprite.SourceFrameCount)) {
            diagnostic = "Native object animation length is outside its source art."; return false;
        }
        var selected = animation.Frame(definition, state, snapshotTick, presentationTick);
        if (selected == state.AnimationFrame) return true;
        return catalog.TryResolveFrame(state.NativeObjectId, selected, out frame!);
    }

    public static bool TryResolve(
        NativeObjectCatalog? catalog,
        ObjectSnapshot? state,
        string? contentManifestHash,
        uint currentLevelId,
        out NativeObjectFrame? frame,
        out string diagnostic,
        uint? setLevelRenderDepth = null)
    {
        frame = null;
        if (catalog is null || state is null) {
            diagnostic = "Native object art is unavailable for this snapshot.";
            return false;
        }
        var isSetLevel = setLevelRenderDepth is { } depth
            && Devilution.Protocol.NativeSetLevelPresentation.Matches(currentLevelId, depth);
        if (state.LevelId != currentLevelId || setLevelRenderDepth.HasValue && !isSetLevel
            || !catalog.SupportsBinding(contentManifestHash, setLevelRenderDepth ?? currentLevelId)) {
            diagnostic = "Native object art is not bound to this content profile and level.";
            return false;
        }
        if (!catalog.TryGetObject(state.NativeObjectId, out _)) {
            diagnostic = $"Native object ID {state.NativeObjectId} is not in the supported {catalog.Location} art family.";
            return false;
        }
        if (isSetLevel && Devilution.Protocol.NativeSetLevelPresentation.IsDoor(state.NativeObjectId)) {
            if (state.CathedralDoor is not null || !state.NativeSetLevelInteractable) {
                diagnostic = "Native set-level door art requires an authoritative set-level door.";
                return false;
            }
        } else if (state.NativeObjectId is 1 or 2) {
            var door = state.CathedralDoor;
            if (door is null
                || door.EntityId != state.EntityId
                || door.LevelId != state.LevelId
                || door.PositionX != state.PositionX
                || door.PositionY != state.PositionY
                || door.NativeObjectId != state.NativeObjectId
                || door.AnimationFrame != state.AnimationFrame
                || !AuthoritativeObjectSelector.HasAuthoritativeInteraction(state)) {
                diagnostic = "Native Cathedral door art requires a consistent authoritative door snapshot.";
                return false;
            }
        } else if (state.NativeObjectId is 42 or 43 or 74 or 75) {
            // L2/L3 doors carry no door record; their frame alone is server-authored (batch 2.2c).
            if (state.CathedralDoor is not null || !AuthoritativeObjectSelector.HasAuthoritativeInteraction(state)) {
                diagnostic = "Native dungeon door art requires an authoritative door snapshot without Cathedral state.";
                return false;
            }
        } else if (state.CathedralDoor is not null) {
            diagnostic = "A non-door native object cannot carry Cathedral door state.";
            return false;
        }

        if (!catalog.TryResolveFrame(state.NativeObjectId, state.AnimationFrame, out var resolved)) {
            diagnostic = $"Native object {state.NativeObjectId} frame {state.AnimationFrame} is outside its source art.";
            return false;
        }
        frame = resolved;
        diagnostic = string.Empty;
        return true;
    }
}
