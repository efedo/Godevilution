namespace Devilution.Diablo;

/** Set maps start with an empty item pool (InitItems). Retain drops in the shared world item owner. */
public sealed partial class DiabloWorldState
{
    internal sealed record SetLevelLoot(uint FinalRandom, IReadOnlySet<int> UniqueFlags,
        IReadOnlyList<AuthoritativeCathedralNativeItemProjection> Drops);

    internal SetLevelLoot PrepareSetLevelDeath(NativeSetLevelBuild map, AuthoritativeCombatTarget target,
        IReadOnlyList<AuthoritativePlayerState> players, AuthoritativeCathedralThemeItemPlayerContext resources,
        bool replacesLootWithBrain)
    {
        var runtime = cathedralItems!;
        var binding = target.NativeInitialization?.Binding
            ?? throw new InvalidDataException("Set-level loot requires an initialized monster.");
        // Saves made before the tomb's king lost his mistaken pack still hold eight copies of him. They drop nothing.
        if (map.Dungeon.Rule.Id == 1 && binding.NativeTypeId == 50 && binding.NativeUniqueId != 1)
            return new(target.MonsterItemSeed, runtime.UniqueItemFlags, []);
        var depth = (int)map.Dungeon.Rule.ParentDepth;
        var policy = runtime.Profile.ItemPolicy with { Depth = depth, CurrentDungeonLevel = depth };
        var loot = new AuthoritativeCathedralMonsterLootRequest(SetLevelItemWorld(map, players),
            runtime.Profile.ItemCatalog, policy, runtime.Profile.MonsterCatalog, binding.NativeTypeId,
            target.MonsterItemSeed, target.PositionX, target.PositionY, target.IsUnique,
            target.IsPlayerMinion && !target.IsBerserked,
            target.IsUnique ? runtime.Profile.UniqueDefinitions.Single(row => row.NativeUniqueId == binding.NativeUniqueId) : null,
            resources) {
                CampaignMode = NativeCampaign!.Mode,
                SetLevelKing = map.Dungeon.Rule.Id == 1 && binding is { NativeTypeId: 50, NativeUniqueId: 1 },
            BetrayerEncounter = IsNativeBetrayerActor(target),
                ReplacesLootWithBrain = replacesLootWithBrain,
            };
        var result = depth <= 4 ? AuthoritativeCathedralMonsterLootGenerator.SpawnLoot(loot)
            : AuthoritativeCathedralMonsterLootGenerator.SpawnLoot(loot, depth == 15
                ? AuthoritativeNativeDungeonFamilyContext.Hell(depth) : AuthoritativeNativeDungeonFamilyContext.Catacombs(depth));
        return new(result.FinalRandomState, result.UniqueItemFlags,
            result.Dropped && result.PlacementSucceeded && result.Item is { } raw
                ? [runtime.ProjectSetLevelDrop(result.SelectedSlot, raw)] : []);
    }

    // objects.cpp OperateChest: SetRndSeed and one CreateRndItem(onlyGood=true) per fixed chest tier.
    internal SetLevelLoot PrepareSetLevelChest(NativeSetLevelBuild map, AuthoritativeWorldObject chest,
        AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> players)
    {
        var raw = map.RawObjects.Objects.Single(row => row.Type == chest.NativeObjectId
            && row.Position.X == chest.PositionX && row.Position.Y == chest.PositionY);
        var runtime = cathedralItems!;
        var depth = (int)map.Dungeon.Rule.ParentDepth;
        var policy = runtime.Profile.ItemPolicy with { Depth = depth, CurrentDungeonLevel = depth };
        var family = depth <= 4 ? AuthoritativeNativeDungeonFamilyContext.Cathedral(depth)
            : depth == 15 ? AuthoritativeNativeDungeonFamilyContext.Hell(depth) : AuthoritativeNativeDungeonFamilyContext.Catacombs(depth);
        var state = SetLevelItemWorld(map, players);
        var seed = raw.RndSeed;
        var drops = new List<AuthoritativeCathedralNativeItemProjection>();
        for (var i = 0; i < raw.Var1; i++) {
            var loot = AuthoritativeCathedralThemeItemWorldGenerator.CreateRandomItem(new(
                state, runtime.Profile.ItemCatalog, policy, seed, chest.PositionX, chest.PositionY,
                OnlyGood: true, PreGenerate: false,
                Player: new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum)), family);
            state = loot.WorldState;
            seed = loot.FinalRandomState;
            if (loot.Item is { } item && loot.PlacementSucceeded)
                drops.Add(runtime.ProjectSetLevelDrop(loot.SelectedSlot, item));
        }
        return new(seed, state.UniqueItemFlags, drops);
    }

    internal uint CommitSetLevelLoot(uint level, SetLevelLoot loot, Func<uint> allocate)
    {
        foreach (var drop in loot.Drops) {
            var entity = allocate();
            WorldItems.Add(entity, ToWorldItem(level, drop with { EntityId = entity }));
        }
        cathedralItems!.RecordSetLevelUniqueFlags(loot.UniqueFlags);
        return loot.FinalRandom;
    }

    private AuthoritativeCathedralThemeItemWorldState SetLevelItemWorld(NativeSetLevelBuild map,
        IReadOnlyList<AuthoritativePlayerState> players)
    {
        const int width = AuthoritativeCathedralThemeItemWorldState.Width;
        const int cells = AuthoritativeCathedralThemeItemWorldState.CellCount;
        var level = map.Dungeon.Rule.LevelId;
        var itemRefs = new int[cells];
        var items = new AuthoritativeCathedralInitialItemState[AuthoritativeCathedralThemeItemWorldState.PoolCapacity];
        Array.Fill(items, new AuthoritativeCathedralInitialItemState());
        var count = 0;
        foreach (var item in WorldItems.Values.Where(value => value.LevelId == level)) {
            if (count == AuthoritativeCathedralThemeItemWorldState.ActiveCapacity)
                break;
            items[count] = new() { ItemIndex = item.State.ItemIndex, PositionX = item.PositionX, PositionY = item.PositionY };
            itemRefs[item.PositionY * width + item.PositionX] = ++count;
        }
        var geometry = projectedLevels[level];
        var solid = new bool[cells];
        foreach (var cell in geometry.BlockedCells) solid[cell] = true;
        var objects = map.RawObjects.Objects;
        var objectSolid = new bool[objects.Count];
        var objectInteractive = new bool[objects.Count];
        var objectRefs = map.RawObjects.TileObjectRefs.ToArray();
        foreach (var slot in map.RawObjects.ActiveObjectIds.Take(map.RawObjects.ActiveObjectCount)) {
            var raw = objects[slot];
            var current = Objects[map.ObjectEntityId(slot)];
            if (current.Destroyed) continue;
            objectSolid[slot] = raw.SolidFlag && (!raw.DoorFlag || !current.Activated);
            objectInteractive[slot] = raw.SelectionRegion != 0 && (raw.DoorFlag || !current.Activated);
        }
        var (playersOnTiles, monsters) = BuildNativeActorRefs(level, players);
        return new(items, Enumerable.Range(0, AuthoritativeCathedralThemeItemWorldState.ActiveCapacity).ToArray(),
            count, itemRefs, playersOnTiles, monsters, objectRefs, solid, new bool[cells],
            objectSolid, objectInteractive, cathedralItems!.UniqueItemFlags);
    }
}

public partial class AuthoritativeCathedralItemRuntime
{
    internal AuthoritativeCathedralNativeItemProjection ProjectSetLevelDrop(int slot, AuthoritativeCathedralInitialItemState raw)
        => ProjectNativeItem(slot, 0, raw.Seed, PriceFor(raw), raw, GetBinding(raw.ItemIndex), profile.ContentInventoryDimensions);

    internal void RecordSetLevelUniqueFlags(IReadOnlySet<int> history)
    {
        var count = uniqueItemFlags.Count;
        uniqueItemFlags.UnionWith(history);
        if (uniqueItemFlags.Count != count) uniqueHistoryVersion++;
    }
}
