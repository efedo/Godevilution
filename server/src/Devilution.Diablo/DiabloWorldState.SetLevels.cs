using Devilution.Domain;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    internal NativeSetLevelBuild? NativeSetLevel(uint levelId) => FindLevelState(levelId)?.SetLevel;

    internal void ConfigureSetLevels(IReadOnlyList<NativeSetLevelBuild> levels)
    {
        foreach (var level in levels) {
            var id = level.Dungeon.Rule.LevelId;
            if (World is null || !World.ContainsLevel(id))
                throw new InvalidDataException("The set-level owner has no trusted backing geometry.");
            Bind(ref LevelStateFor(id).SetLevel, level);
            RefreshSetLevel(id);
        }
    }

    // SetMapMonsters installs the DUN markers before the secret rooms are
    // opened. Only the exact untouched spawn may occupy closed geometry.
    private bool IsNativeSetLevelSpawn(AuthoritativeCombatTarget target)
    {
        if (target.IsMoving || target.NativeInitialization is not { } native
            || NativeSetLevel(target.LevelId) is not { } set)
            return false;
        var initial = set.Monsters.FirstOrDefault(actor => actor.EntityId == target.EntityId)?.NativeInitialization;
        return initial is not null && initial.Binding == native.Binding
            && (target.PositionX, target.PositionY) == (initial.InitialState.Tile.X, initial.InitialState.Tile.Y);
    }

    // LoadMapObjects installs authored objects even inside unopened rooms.
    private bool IsNativeSetLevelObjectSpawn(AuthoritativeWorldObject value)
    {
        var set = NativeSetLevel(value.LevelId);
        if (set is null || (uint)value.PositionX >= 112 || (uint)value.PositionY >= 112) return false;
        var reference = set.RawObjects.TileObjectRefs[value.PositionY * 112 + value.PositionX];
        if (reference <= 0) return false;
        var raw = set.RawObjects.Objects[reference - 1];
        return set.ObjectEntityId(raw.Slot) == value.EntityId && raw.Type == value.NativeObjectId
            && (raw.Position.X, raw.Position.Y) == (value.PositionX, value.PositionY);
    }

    private bool IsNativeSetObjectSolid(uint levelId, int x, int y)
    {
        var set = NativeSetLevel(levelId);
        if (set is null || (uint)x >= 112 || (uint)y >= 112) return false;
        var reference = set.RawObjects.TileObjectRefs[y * 112 + x];
        if (reference == 0) return false;
        var raw = set.RawObjects.Objects[Math.Abs(reference) - 1];
        return raw.SolidFlag && Objects.TryGetValue(set.ObjectEntityId(raw.Slot), out var current) && !current.Destroyed
            && (!raw.DoorFlag || !current.Activated);
    }

    internal void OpenSetLevelDoorsForMonster(AuthoritativeCombatTarget monster)
    {
        foreach (var door in Objects.Values) {
            if (door.LevelId != monster.LevelId || door.Activated || door.NativeObjectId is not (1 or 2)
                || Math.Abs(door.PositionX - monster.PositionX) > 1 || Math.Abs(door.PositionY - monster.PositionY) > 1)
                continue;
            ToggleSetLevelDoor(door);
        }
    }

    internal void ToggleSetLevelDoor(AuthoritativeWorldObject door)
    {
        door.Activated = !door.Activated;
        door.MissilePassable = door.Activated;
        door.AnimationFrame += door.Activated ? 2 : -2;
        RefreshSetLevel(door.LevelId);
        PlayNativeEffect(door.Activated ? "DoorOpen" : "DoorClose", door);
    }

    internal void RefreshSetLevel(uint id, bool resync = false)
    {
        if (FindLevelState(id) is not { SetLevel: { } build } state) return;
        if (resync && id == NativeSetLevelPresentation.BetrayerLevelId && NativeBetrayerQuest is { Variable1: >= 4 })
            state.BetrayerMapResynced = true;
        projectedLevels[id] = ProjectSetLevel(build);
        state.NativeVision = null;
    }

    // ObjChangeMapResync reapplies linked switch/crux regions, then resynchronizes doors.
    private AuthoritativeLevel ProjectSetLevel(NativeSetLevelBuild build)
    {
        var rule = build.Dungeon.Rule;
        var objects = Objects.Values.Where(value => value.LevelId == rule.LevelId).ToArray();
        var operated = objects.Where(value => value.Activated || value.Destroyed)
            .Select(value => (value.PositionX, value.PositionY)).ToHashSet();
        var level = build.Dungeon.Project(operated, rule.Id == 5 ? NativeBetrayerQuest?.Variable1 ?? 0 : 0,
            FindLevelState(rule.LevelId)!.BetrayerMapResynced);
        if (rule.RenderDepth == 1) {
            var doors = AuthoritativeCathedralDoors.DiscoverNativePoolPrefix(level, build.Dungeon.Objects.Length);
            level = doors.Level;
            foreach (var candidate in doors.Candidates) {
                if (candidate.Door is { } door && objects.Any(value => value.PositionX == door.PositionX
                        && value.PositionY == door.PositionY && value.NativeObjectId == (uint)door.Kind && value.Activated))
                    level = AuthoritativeCathedralDoors.DeltaOpen(level, door).Level;
            }
        } else {
            var pieces = level.NativePieceLayer.ToArray();
            var special = level.NativeSpecialLayer.ToArray();
            foreach (var value in objects) {
                var cell = value.PositionY * level.Width + value.PositionX;
                switch (value.NativeObjectId) {
                case 42 or 43:
                    var left = value.NativeObjectId == 42;
                    pieces[cell] = value.Activated ? (left ? (ushort)12 : (ushort)16) : (left ? (ushort)537 : (ushort)539);
                    special[cell] = value.Activated ? (left ? (ushort)5 : (ushort)6) : (ushort)0;
                    break;
                case 74 or 75:
                    pieces[cell] = value.Activated ? (value.NativeObjectId == 74 ? (ushort)537 : (ushort)540)
                        : (value.NativeObjectId == 74 ? (ushort)530 : (ushort)533);
                    break;
                }
            }
            var solid = Cells(AuthoritativeDunTileFlags.Solid);
            var missiles = Cells(AuthoritativeDunTileFlags.BlockMissile);
            level = AuthoritativeCathedralDoors.CopyLevel(level, pieces, special, solid, missiles,
                solid, missiles, Cells(AuthoritativeDunTileFlags.BlockLight | AuthoritativeDunTileFlags.Solid));

            int[] Cells(AuthoritativeDunTileFlags flags) => Enumerable.Range(0, pieces.Length)
                .Where(cell => (level.NativePieceProperties.GetValueOrDefault(pieces[cell]) & flags) != 0).ToArray();
        }
        var poisoned = rule.Id == 4 && (!Quests.TryGetValue(rule.QuestId, out var water) || !water.Completed);
        return AuthoritativeCathedralDoors.CopyLevel(level, paletteVariant: poisoned ? 1U : 2U, renderDepth: rule.RenderDepth);
    }

    internal void BeginNativeSetLevel(NativeSetLevelBuild level)
    {
        var rule = level.Dungeon.Rule;
        var quest = Quests[rule.QuestId];
        if (quest.Active || quest.Completed) return;
        if (rule.Id is 1 or 4) quest.Active = true;
        if (rule.Id == 1) quest.Variable1 = 1;
    }

    // CheckQuests waits until ProcessMonsters leaves only the four golem reservations.
    internal void CheckPoisonedWater(IEnumerable<AuthoritativePlayerState> players)
    {
        var water = Devilution.Domain.NativeSetLevelPresentation.PoisonedWaterLevelId;
        if (NativeSetLevel(water) is null || !Quests.TryGetValue(AuthoritativeNativeCampaign.PoisonedWater, out var quest)
            || !quest.Active || quest.Completed || CombatTargets.Values.Any(target => target.LevelId == water && !target.IsPlayerMinion))
            return;
        foreach (var player in players) {
            if (player.LevelId != water || player.Life <= 0) continue;
            quest.Logged = true;
            CompleteSetLevelQuest(quest);
            // CreateTown draws the clean fountain after Q_PWATER becomes done.
            ApplyNativeTownMutation(AuthoritativeNativeTownMutation.CleanFountain);
            RefreshSetLevel(water);
            PlayNativeEffect("QuestDone", water, player.PositionX, player.PositionY, player.EntityId, player.EntityId);
            break;
        }
    }

    internal void CompleteNativeKingQuest(AuthoritativeCombatTarget monster, AuthoritativePlayerState player)
    {
        if (monster.NativeInitialization?.Binding is not { NativeTypeId: 50, NativeUniqueId: 1 }
            || NativeSetLevel(monster.LevelId)?.Dungeon.Rule.Id != 1
                && !(NativeCampaign is { SetLevelsEnabled: true, Mode: NativeQuestMode.Multiplayer } && monster.LevelId == 3)
            || !Quests.TryGetValue(NativeSetLevelRule.LeoricQuest, out var quest) || quest.Unavailable || quest.Completed)
            return;
        CompleteSetLevelQuest(quest);
        NativeAudio?.ScheduleLocal(DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "RestWellLeoricIllFindYourSon"), player, 30);
    }

    private static void CompleteSetLevelQuest(AuthoritativeQuestState quest)
    {
        quest.Active = false;
        quest.Completed = true;
        quest.Progress = quest.RequiredProgress;
    }
}
