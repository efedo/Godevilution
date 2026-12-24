using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    /** cursor.cpp DrawItem: the icon through plrgfx/infra.trn in the active palette (NativeItemTint). */
    partial void TintUnusableIcon(ItemStateSnapshot item, ref Texture2D? texture)
    {
        if (nativeUi?.Catalog is not { } catalog
            || !NativeItemPresentation.TryIcon(nativeItemIcons.Catalog, item, nativeItemIcons.Hash, nativeItemIcons.Level, out var selection))
            return;
        texture = nativeItemIcons.TranslatedIcon(selection.Region, nativePalette, catalog.Translation(NativeItemTint.Translation).Span,
            catalog.Palette(nativePalette).Span) ?? texture;
    }
}
