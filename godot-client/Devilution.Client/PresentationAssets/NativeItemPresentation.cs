using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

public readonly record struct NativeSpriteSelection(NativeSpriteClip Clip, NativeSpriteFrame Region);
public readonly record struct NativeSpriteDrawObservation(ulong Tick, uint EntityId, uint LevelId, int? Graphic, bool Native, bool OnScreen, string? Diagnostic);

/** Existing floor items rest on entry/resume; additions after that baseline play the native one-tick drop cycle. */
public sealed class NativeItemPresentation
{
    private readonly Dictionary<uint, (uint Seed, uint Level, double? Start)> drops = [];
    private readonly List<uint> removed = [];
    private readonly HashSet<uint> present = [];
    private uint? admittedLevel;
    public void Reset() { drops.Clear(); admittedLevel = null; }
    public void ObserveSnapshot(IEnumerable<WorldItemSnapshot> items, uint level, double tick)
    {
        // Level-bound state is refreshed only at snapshot admission, never by the per-frame draw loop.
        var entering = admittedLevel != level;
        if (entering) { drops.Clear(); admittedLevel = level; }
        removed.Clear(); present.Clear();
        foreach (var item in items) if (item.LevelId == 0 || item.LevelId == level) {
            present.Add(item.EntityId);
            if (!drops.TryGetValue(item.EntityId, out var old) || old.Seed != item.ItemSeed || old.Level != item.LevelId)
                drops[item.EntityId] = (item.ItemSeed, item.LevelId, entering ? null : tick);
        }
        foreach (var entry in drops) if (!present.Contains(entry.Key)) removed.Add(entry.Key);
        foreach (var id in removed) drops.Remove(id);
    }
    public bool TryFloor(NativeSpriteCatalog? catalog, WorldItemSnapshot item, string? hash, uint level, double tick, out NativeSpriteSelection selection)
    {
        selection = default;
        if (item.State is not { HasNativeCursorGraphic: true } state || catalog is null
            || !catalog.TryGetClip("floor", state.NativeCursorGraphic, hash, level, out var clip)) return false;
        var start = drops.TryGetValue(item.EntityId, out var drop) ? drop.Start : null;
        var elapsed = start is { } began && double.IsFinite(tick) ? Math.Max(0, tick - began) : clip.Frames.Count - 1;
        // Magic Rock is the native perpetual exception, including when loaded from a level delta.
        var rockTime = start is { } rockStart ? tick - rockStart : tick;
        // items.cpp ProcessItems stops on the last drop frame. All three gold cursors share goldflip.
        var frame = clip.Id == 9 ? (int)(Math.Floor(double.IsFinite(rockTime) ? Math.Max(0, rockTime) : 0) % Math.Min(10, clip.Frames.Count))
            : (int)Math.Min(clip.Frames.Count - 1, Math.Floor(elapsed));
        selection = new(clip, clip.Frames[frame]); return true;
    }
    /** The ordinary HUD selection is its carried cursor until a confirmed server-held item takes precedence. */
    // world_renderer.cpp DrawCursor centers a carried item on the pointer (integer half-size).
    public static (int X, int Y) CursorOffset(int width, int height) => (-width / 2, -height / 2);
    public static ItemStateSnapshot? HeldIconState(PlayerSnapshot? player, PlayerItemReference? selection)
    {
        if (player?.HeldItem is { } held) return held.State;
        if (player is null || selection is null) return null;
        ItemStateSnapshot? state = null;
        switch (selection.Location) {
        case PlayerItemLocation.Inventory:
            if (selection.Slot < player.Inventory.Count) state = player.Inventory[(int)selection.Slot].State;
            break;
        case PlayerItemLocation.Belt:
            foreach (var item in player.Belt) if (item.Slot == selection.Slot) { state = item.State; break; }
            break;
        case PlayerItemLocation.Equipment:
            foreach (var item in player.Equipment) if (item.Slot == selection.Slot) { state = item.State; break; }
            break;
        case PlayerItemLocation.Stash:
            if (player.StashOpen) foreach (var item in player.Stash) if (item.Page == selection.Page && item.Cell == selection.Slot) { state = item.Item?.State; break; }
            break;
        }
        return state is { Deleted: false } && (selection.StableItemId == 0 || state.StableItemId == selection.StableItemId) ? state : null;
    }
    public static bool TryIcon(NativeSpriteCatalog? catalog, ItemStateSnapshot? item, string? hash, uint level, out NativeSpriteSelection selection)
    {
        selection = default;
        if (item is not { HasNativeCursorGraphic: true } || catalog is null
            || !catalog.TryGetClip("icon", item.NativeCursorGraphic, hash, level, out var clip)) return false;
        selection = new(clip, clip.Frames[0]); return true;
    }
}
