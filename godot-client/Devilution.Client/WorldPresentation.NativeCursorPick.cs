using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/**
 * Native cursor selection (cursor.cpp CheckCursorActions) for monsters, other players, objects and floor items.
 * Each actor draw records its sprite; picking tests those sprites pixel by pixel, then the native tile offsets,
 * and returns the selected entity with its tile (cursPosition), which hover and clicks then target.
 */
public partial class WorldPresentation
{
    private const int MaximumPickSprites = 4096;
    private readonly Dictionary<(NativeHoverKind Kind, uint Id), (Texture2D Texture, Rect2 Destination, Rect2 Source, CanvasItem? Canvas, ulong Generation)> nativePickSprites = [];
    private readonly List<NativePickCandidate> nativePickCandidates = [];
    private ulong nativePickGeneration;
    private uint? nativePickLevel;
    private bool? nativePickEnabled;

    /** Native skips sprite selection when headless or in demos; bots and journeys keep exact tiles here too. */
    private bool NativePickEnabled => nativePickEnabled ??= NativeCursorPick.Enabled(DisplayServer.GetName() == "headless",
        !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE")));

    /** Each world draw starts a generation; sprites drawn straight onto this node count only for the current one. */
    private void BeginPickSpriteFrame()
    {
        nativePickGeneration++;
        if (nativePickLevel != currentLevel.Id) {
            nativePickLevel = currentLevel.Id;
            nativePickSprites.Clear();
        }
    }

    private void NotePickSprite(NativeHoverKind kind, uint id, Texture2D texture, Rect2 destination, Rect2 source)
    {
        if (!NativePickEnabled) return;
        if (nativePickSprites.Count >= MaximumPickSprites && !nativePickSprites.ContainsKey((kind, id))) nativePickSprites.Clear();
        nativePickSprites[(kind, id)] = (texture, destination, source, drawingCanvas, nativePickGeneration);
    }

    /** False when the native scene is not active; otherwise the selected entity, or null over nothing selectable. */
    internal bool TryNativeCursorPick(Vector2 screenPosition, bool monsters, out NativePickCandidate? pick)
    {
        pick = null;
        var current = snapshot;
        if (!NativePickEnabled || nativeSceneViewport is not { } view || current?.Players.FirstOrDefault() is not { } player) return false;
        var point = ToLocal(screenPosition);
        if (!view.ContainsViewportPoint(point.X, point.Y)) return true;
        var tile = NativeTownerPicking.ResolveTile(view, point.X, point.Y, out var flip);
        var town = player.LevelId == 0;
        nativePickCandidates.Clear();
        static bool Near((int X, int Y) tile, int x, int y) => x >= tile.X - 2 && x <= tile.X + 6 && y >= tile.Y - 2 && y <= tile.Y + 6;
        if (!town && monsters)
            foreach (var monster in current.Monsters)
                if (Near(tile, monster.PositionX, monster.PositionY)
                    && AuthoritativeTargetSelector.SelectMonsterTarget(current, player.EntityId, monster.PositionX, monster.PositionY) == monster.EntityId)
                    AddPickCandidate(NativeHoverKind.Monster, monster.EntityId, monster.PositionX, monster.PositionY,
                        NativeCursorPick.MonsterRegion(monster.HasNativeMonsterType ? monster.NativeMonsterType : null));
        foreach (var other in current.Players.Skip(1))
            if (other.LevelId == player.LevelId && Near(tile, other.PositionX, other.PositionY))
                AddPickCandidate(NativeHoverKind.Player, other.EntityId, other.PositionX, other.PositionY, NativeCursorPick.BottomMiddle);
        foreach (var @object in current.Objects)
            if (Near(tile, @object.PositionX, @object.PositionY) && HoverObjectEntityIdAt(new(@object.PositionX, @object.PositionY)) == @object.EntityId)
                AddPickCandidate(NativeHoverKind.Object, @object.EntityId, @object.PositionX, @object.PositionY,
                    @object.CathedralDoor is { } door ? (NativeSelectionRegion)(door.SelectionRegion & 7) : NativeCursorPick.ObjectRegion(@object.NativeObjectId),
                    NativeCursorPick.ObjectFootprint(@object.NativeObjectId));
        foreach (var item in current.WorldItems)
            if (Near(tile, item.PositionX, item.PositionY) && WorldItemEntityIdAt(new(item.PositionX, item.PositionY)) == item.EntityId)
                AddPickCandidate(NativeHoverKind.Item, item.EntityId, item.PositionX, item.PositionY, NativeCursorPick.BottomMiddle);
        pick = NativeCursorPick.Select(nativePickCandidates, tile, flip, town, monsters, point.X, point.Y);
        return true;
    }

    /** An object the cursor may select: an operable object, or a native barrel that a click breaks. */
    internal uint? HoverObjectEntityIdAt(Vector2I target)
        => ObjectEntityIdAt(target) ?? AuthoritativeObjectSelector.SelectNativeMeleeBarrelAt(snapshot, target.X, target.Y)?.EntityId;

    private void AddPickCandidate(NativeHoverKind kind, uint id, int x, int y, NativeSelectionRegion region,
        NativePickFootprint footprint = NativePickFootprint.Single)
    {
        NativePickSprite? sprite = null;
        // A retained actor canvas that is hidden or culled no longer shows its sprite.
        if (nativePickSprites.TryGetValue((kind, id), out var drawn)
            && (drawn.Canvas is null ? drawn.Generation == nativePickGeneration : GodotObject.IsInstanceValid(drawn.Canvas) && drawn.Canvas.IsVisibleInTree())
            && CanvasOffset(drawn.Canvas) is { } offset) {
            var destination = drawn.Destination;
            sprite = new(destination.Position.X + offset.X, destination.Position.Y + offset.Y, destination.Size.X, destination.Size.Y,
                (int)drawn.Source.Position.X, (int)drawn.Source.Position.Y, (int)drawn.Source.Size.X, (int)drawn.Source.Size.Y,
                NativeWorldAtlasTexture.Opacity(drawn.Texture is CanvasTexture { DiffuseTexture: { } diffuse } ? diffuse : drawn.Texture)
                    ?? NativeWorldAtlasTexture.Opacity(drawn.Texture));
        }
        nativePickCandidates.Add(new(kind, id, x, y, region, sprite, footprint));
    }

    /** The drawing canvas's offset in this node's pixels; retained canvases move with the camera without redrawing. */
    private Vector2? CanvasOffset(CanvasItem? canvas)
    {
        var offset = Vector2.Zero;
        for (Node? node = canvas; node is not null && !ReferenceEquals(node, this) && node is not Viewport; node = node.GetParent()) {
            if (!GodotObject.IsInstanceValid(node)) return null;
            if (node is Node2D node2D) offset += node2D.Position;
        }
        return canvas is null || GodotObject.IsInstanceValid(canvas) && canvas.IsInsideTree() ? offset : null;
    }
}
