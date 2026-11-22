using Devilution.Engine;
using static Devilution.Diablo.AuthoritativeHellQuests;

namespace Devilution.Diablo;

public partial class AuthoritativeCathedralItemRuntime
{
    // items.cpp SpawnUnique uses GetSuperItemSpace even when the requested tile is free.
    internal AuthoritativeCathedralNativeItemProjection? CreateLachdananReward(uint levelId, int x, int y,
        AuthoritativePlayerState player, AuthoritativeCathedralItemOccupancyContext occupancy,
        Func<uint> allocateEntityId, DeterministicLegacyRandom random)
    {
        var level = GetLevel(levelId);
        if (level.ActiveItemCount == AuthoritativeCathedralInitialItemGenerator.ActiveCapacity)
            return null;
        var slot = level.ActiveItemIds[level.ActiveItemCount];
        var placement = AuthoritativeCathedralThemeItemWorldGenerator.PlaceCatacombsQuestUnique(
            BuildWorldState(levelId, occupancy), x, y, slot, random, exact: false);
        if (!placement.Succeeded)
            return null;
        var projection = ProjectCatacombsQuestItem(slot, allocateEntityId(), placement.X, placement.Y,
            VeilOfSteel, VeilUnique, level.Depth, player, random);
        if (!TryAddWorldItem(levelId, projection, out var allocated) || allocated != slot)
            throw new InvalidDataException("The native Veil of Steel lost its allocated pool cell.");
        return projection;
    }
}
