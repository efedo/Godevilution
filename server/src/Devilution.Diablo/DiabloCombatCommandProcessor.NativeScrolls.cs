namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** inventory.cpp ConsumeScroll: after admission, potion use may compact the selected inventory slot. */
    private DiabloCastIntent NativeScrollSourceAtEffect(AuthoritativePlayerState player, DiabloCastIntent intent)
    {
        if (intent.Source != DiabloCastSourceKind.ConsumableItem || intent.SourceItem is not { } selected
            || selected.Location is not (DiabloPlayerItemLocation.Inventory or DiabloPlayerItemLocation.Belt)) return intent;
        // Native prefers the selected slot if it still holds this spell, then searches inventory and belt.
        var reference = selected with { StableItemId = 0 };
        if (DiabloPlayerItemAccess.TryGet(player, reference, out var item) && IsMatchingConsumableItem(item.State, intent.SpellId))
            return intent with { SourceItem = reference };
        for (var index = 0; index < player.Inventory.Count; index++)
            if (IsMatchingConsumableItem(player.Inventory[index].State, intent.SpellId))
                return intent with { SourceItem = new(DiabloPlayerItemLocation.Inventory, (uint)index) };
        foreach (var belt in player.Belt.OrderBy(value => value.Slot))
            if (IsMatchingConsumableItem(belt.State, intent.SpellId))
                return intent with { SourceItem = new(DiabloPlayerItemLocation.Belt, belt.Slot) };
        return intent;
    }
}
