using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * cursor.cpp DrawItem: an item whose requirements are not met (_iStatFlag false) is drawn through the infravision
 * translation (plrgfx/infra.trn), which turns it red. The item atlases keep their palette indices, so the icon is
 * redrawn exactly: each opaque pixel's index goes through the table and then the active palette.
 */
internal static class NativeItemTint
{
    internal const string Translation = NativeWorldPalette.InfraTranslation;
    internal const uint LeftHandSlot = 4, RightHandSlot = 5;

    /** DrawInv: a two-handed weapon in the left hand is drawn again, blended, in the empty right-hand slot. */
    internal static ItemStateSnapshot? TwoHandedGhost(PlayerSnapshot? player)
    {
        if (player is null) return null;
        ItemStateSnapshot? left = null;
        foreach (var slot in player.Equipment) {
            if (slot.Slot == RightHandSlot && slot.State is { Deleted: false }) return null;
            if (slot.Slot == LeftHandSlot) left = slot.State;
        }
        return left is { Deleted: false, EquipLocation: NativeItemRules.LocTwoHand } ? left : null;
    }

    /** RGBA8 pixels for an atlas region; transparent where the atlas is transparent. */
    internal static byte[] Translate(ReadOnlySpan<byte> indices, int atlasWidth, Func<int, int, bool> opaque, int x, int y,
        int width, int height, ReadOnlySpan<byte> translation, ReadOnlySpan<byte> rgb)
    {
        if (translation.Length != 256 || rgb.Length < 256 * 3) throw new ArgumentException("A 256-entry table and palette are required.");
        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++) {
            for (var column = 0; column < width; column++) {
                var ax = x + column;
                var ay = y + row;
                if (!opaque(ax, ay)) continue;
                var color = translation[indices[ay * atlasWidth + ax]] * 3;
                var target = (row * width + column) * 4;
                pixels[target] = rgb[color];
                pixels[target + 1] = rgb[color + 1];
                pixels[target + 2] = rgb[color + 2];
                pixels[target + 3] = 255;
            }
        }
        return pixels;
    }
}
