using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** The palette-index drawing of DrawInv and DrawInvBelt: slot backs, sprite anchors and the blended two-handed copy. */
internal static class NativeInventoryRaster
{
    private const int CellPixels = 28, CellPitch = 29;
    internal const int GhostSlot = NativeInvSlots.HandRight;

    // DrawInv slotPos (the bottom-left pixel) and slotSize, by body slot.
    private static readonly (int X, int Bottom, int Columns, int Rows)[] Slots = [
        (133, 59, 2, 2), (48, 205, 1, 1), (249, 205, 1, 1), (205, 60, 1, 1), (17, 160, 2, 3), (248, 160, 2, 3), (133, 160, 2, 3),
    ];

    /** The translation id of an item's slot back; NativeUiPack resolves it through NativeUiSlotBack. */
    internal static string SlotBack(int magical) => magical switch { 1 => "slot/magic", 2 => "slot/unique", _ => "slot/item" };

    /** The rectangle InvDrawSlotBack recolours for a body slot, in inventory-sheet pixels. */
    internal static NativeUiRect BodyBack(int slot)
    {
        var (x, bottom, columns, rows) = Slots[slot];
        return new(x, bottom - rows * CellPixels + 1, columns * CellPixels, rows * CellPixels);
    }

    /** The same for one inventory grid cell, and for a belt slot in main-panel pixels. */
    internal static NativeUiRect CellBack(int cell)
    {
        var rect = NativeHudGeometry.InventoryCell(cell);
        return new(rect.X, rect.Y + 1, CellPixels, CellPixels);
    }

    internal static NativeUiRect BeltBack(int slot) => new(205 + slot * CellPitch, 6, CellPixels, CellPixels);

    /** Where DrawInv puts a worn item's sprite, in sheet pixels: items smaller than a 2x3 slot are centred in it. */
    internal static (int X, int Y) BodySprite(int slot, int width, int height)
    {
        var (x, bottom, _, rows) = Slots[slot];
        if (rows == 3) {
            if (width == CellPixels) x += CellPixels / 2;
            if (height != 3 * CellPixels) bottom -= CellPixels / 2;
        }
        return (x, bottom - height + 1);
    }

    /** A grid or belt sprite hangs from the bottom of its lowest cell; the offset is from its top-left cell. */
    internal static int CellSpriteTop(int rows, int height) => Math.Max(1, rows) * CellPitch - height;

    /** ClxDrawBlended's place for the two-handed copy: the right hand, one pixel to the left. */
    internal static (int X, int Y) GhostSprite(int width, int height)
    {
        var (x, bottom, _, _) = Slots[GhostSlot];
        return (x + (width == CellPixels ? CellPixels / 2 : 0) - 1, bottom - height + 1);
    }

    /**
     * ClxDrawBlended: every sprite pixel becomes paletteTransparencyLookup[sprite][sheet], over the sheet as its slot
     * back left it. RGBA8, transparent where the sprite is.
     */
    internal static byte[] Blend(int width, int height, Func<int, int, byte?> sprite, Func<int, int, byte?> sheet, int magical,
        ReadOnlySpan<byte> lookup, ReadOnlySpan<byte> rgb)
    {
        if (lookup.Length != 256 * 256 || rgb.Length < 256 * 3) throw new ArgumentException("A blend table and palette are required.");
        var back = NativeUiSlotBack.Find(SlotBack(magical)).Span;
        var (left, top) = GhostSprite(width, height);
        var slot = BodyBack(GhostSlot);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++) {
                if (sprite(x, y) is not { } front) continue;
                var behind = sheet(left + x, top + y) ?? 0;
                if (slot.Contains(left + x, top + y)) behind = back[behind];
                var color = lookup[front * 256 + behind] * 3;
                var at = (y * width + x) * 4;
                rgb.Slice(color, 3).CopyTo(pixels.AsSpan(at, 3));
                pixels[at + 3] = 255;
            }
        return pixels;
    }

    /** The slot backs DrawInv draws: worn items, the right hand under a two-handed weapon, then the grid cells. */
    internal static IEnumerable<(NativeUiRect Rect, int Magical)> Backs(PlayerSnapshot player, IReadOnlyList<int> occupants,
        NativeItemPlace? lifted)
    {
        foreach (var worn in player.Equipment) {
            if (worn.Slot >= Slots.Length || worn.State is not { Deleted: false } state
                || lifted is { Location: PlayerItemLocation.Equipment } body && body.Slot == worn.Slot) continue;
            yield return (BodyBack((int)worn.Slot), state.Magical);
            if (worn.Slot == NativeInvSlots.HandLeft && state.EquipLocation == NativeItemRules.LocTwoHand)
                yield return (BodyBack(GhostSlot), state.Magical);
        }
        for (var cell = 0; cell < occupants.Count; cell++) {
            var index = occupants[cell];
            if (index < 0 || index >= player.Inventory.Count || player.Inventory[index].State is not { Deleted: false } state
                || lifted is { Location: PlayerItemLocation.Inventory } held && held.Slot == index) continue;
            yield return (CellBack(cell), state.Magical);
        }
    }

    /** DrawStash's slot backs for one page, in stash-panel pixels. */
    internal static IEnumerable<(NativeUiRect Rect, int Magical)> StashBacks(PlayerSnapshot player, uint page, NativeItemPlace? lifted)
    {
        var occupants = StashLayout.Build(player.Stash, page).Occupants;
        for (var cell = 0; cell < occupants.Count; cell++) {
            if (occupants[cell] < 0) continue;
            var entry = player.Stash[occupants[cell]];
            if (entry.Item?.State is not { Deleted: false } state
                || lifted is { Location: PlayerItemLocation.Stash } held && held.Page == entry.Page && held.Slot == entry.Cell) continue;
            var rect = NativeInvSlots.StashCell(cell % NativeInvSlots.StashColumns, cell / NativeInvSlots.StashColumns);
            yield return (new(rect.X, rect.Y, CellPixels, CellPixels), state.Magical);
        }
    }
}
