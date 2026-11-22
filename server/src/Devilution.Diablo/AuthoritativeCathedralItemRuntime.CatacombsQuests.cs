using Devilution.Engine;

namespace Devilution.Diablo;

public partial class AuthoritativeCathedralItemRuntime
{
    internal AuthoritativeCathedralNativeItemProjection? CreateCatacombsQuestItem(uint levelId, int x, int y,
        int nativeItemIndex, int uniqueIndex, AuthoritativePlayerState player,
        AuthoritativeCathedralItemOccupancyContext occupancy, Func<uint> allocateEntityId, DeterministicLegacyRandom random)
    {
        var level = GetLevel(levelId);
        if (level.ActiveItemCount == AuthoritativeCathedralInitialItemGenerator.ActiveCapacity)
            return null;
        var slot = level.ActiveItemIds[level.ActiveItemCount];
        if (uniqueIndex >= 0) {
            var placement = AuthoritativeCathedralThemeItemWorldGenerator.PlaceCatacombsQuestUnique(
                BuildWorldState(levelId, occupancy), x, y, slot, random, exact: true);
            if (!placement.Succeeded)
                return null;
            (x, y) = (placement.X, placement.Y);
        }
        var projection = ProjectCatacombsQuestItem(slot, allocateEntityId(), x, y,
            nativeItemIndex, uniqueIndex, level.Depth, player, random);
        if (!TryAddWorldItem(levelId, projection, out var allocated) || allocated != slot)
            throw new InvalidDataException("Native Catacombs quest item lost its allocated pool cell.");
        return projection;
    }

    internal AuthoritativeCathedralNativeItemProjection ProjectCatacombsQuestItem(int slot, uint entityId, int x, int y,
        int nativeItemIndex, int uniqueIndex, int depth, AuthoritativePlayerState player, DeterministicLegacyRandom random)
    {
        var item = AuthoritativeCathedralThemeItemGenerator.CreateCatacombsQuestItem(x, y, nativeItemIndex, uniqueIndex,
            profile.ItemCatalog, profile.ItemPolicy with { Depth = depth, CurrentDungeonLevel = depth },
            new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum), random);
        if (uniqueIndex >= 0)
            uniqueItemFlags.Add(uniqueIndex);
        return ProjectNativeItem(slot, entityId, item.Seed, PriceFor(item), item, GetBinding(item.ItemIndex),
            profile.ContentInventoryDimensions);
    }
}
