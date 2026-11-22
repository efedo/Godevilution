using Devilution.Engine;
using static Devilution.Diablo.AuthoritativeCatacombsQuestAssets;

namespace Devilution.Diablo;

internal sealed partial class AuthoritativeNativePopulationBindings
{
    internal AuthoritativeCatacombsQuestGeometry? CatacombsQuests { get; init; }

    private bool IsCatacombsQuestObjectProjection(DiabloObjectState current, DiabloObjectState expected,
        AuthoritativeCathedralPopulationObjectState raw)
    {
        if (CatacombsQuests is null
            || current with { AnimationFrame = expected.AnimationFrame, Activated = expected.Activated } != expected)
            return false;
        if (CatacombsQuests.IsDeferredObject((uint)raw.Type, raw.Position.X, raw.Position.Y))
            return !current.Activated && current.AnimationFrame is >= 1 && current.AnimationFrame <= raw.AnimLength;
        if (expected.QuestId == 0)
            return false;
        return raw.Type == Pedestal
            ? current.AnimationFrame > raw.AnimFrame && current.AnimationFrame <= raw.AnimFrame + 3
                && current.Activated == (current.AnimationFrame == raw.AnimFrame + 3)
            : raw.Type is BlindBook or BloodBook or ChamberBook && current.AnimationFrame == raw.AnimFrame + 1 && !current.Activated;
    }
}

public sealed partial class DiabloWorldState
{
    private void RefreshCatacombsQuestGeometry(uint levelId)
    {
        var level = levelStates[levelId];
        var doors = level.DungeonDoorLevel!;
        if (level.DungeonDoorOwner?.CatacombsQuests is { } quest) {
            var progress = Objects.Values.SingleOrDefault(value => value.LevelId == levelId && value.NativeObjectId == (quest.SetPieceQuest switch {
                Valor => Pedestal, Blind => BlindBook, Chamber => ChamberBook, _ => uint.MaxValue,
            }));
            var initialFrame = progress?.NativeObjectId == ChamberBook ? 4 : 1;
            var doorCells = nativeCatacombsDoorsByEntityId.Values.Where(value => value.LevelId == levelId)
                .Select(value => value.State.PositionY * doors.Width + value.State.PositionX).ToHashSet();
            level.CatacombsQuestLevel = quest.Apply(doors, (progress?.AnimationFrame ?? initialFrame) - initialFrame, doorCells);
        }
        projectedLevels[levelId] = level.CatacombsQuestLevel ?? doors;
    }

    internal void UpdateCatacombsQuestGeometry(uint levelId) => RefreshCatacombsQuestGeometry(levelId);

    internal bool ProjectsCatacombsQuestObject(AuthoritativeWorldObject value)
        => NativeCampaign?.CatacombsQuestsEnabled != true
            || NativePopulationForLevel(value.LevelId)?.CatacombsQuests?.IsDeferredObject(value.NativeObjectId,
                value.PositionX, value.PositionY) != true
            || Objects.Values.Any(other => other.LevelId == value.LevelId && other.NativeObjectId == Pedestal && other.Activated);

    internal void StartCatacombsQuestTorches(uint levelId, ulong tick, DeterministicLegacyRandom random)
    {
        var owner = NativePopulationForLevel(levelId)!;
        foreach (var slot in owner.InitialState.ActiveObjectIds.Take(owner.InitialState.ActiveObjectCount)) {
            var row = owner.InitialState.ObjectSlots[slot];
            if (owner.CatacombsQuests!.IsDeferredObject((uint)row.Type, row.Position.X, row.Position.Y)
                && Objects.Values.FirstOrDefault(value => value.LevelId == levelId && value.NativeObjectId == (uint)row.Type
                    && value.PositionX == row.Position.X && value.PositionY == row.Position.Y) is { } lamp) {
                // SetupObject on the current tick. Store the periodic phase in the
                // existing frame field so the lit map resumes on the same cursor.
                var count = random.GenerateRnd(row.AnimDelay);
                var frame = random.GenerateRnd((int)row.AnimLength - 1);
                if (row.AnimDelay != 1 || count != 0 || frame < 0)
                    throw new InvalidDataException("Unsupported native Blood2 torch animation.");
                lamp.AnimationFrame = 1 + (frame + (int)row.AnimLength - (int)(tick % row.AnimLength)) % (int)row.AnimLength;
            }
        }
    }

    private void MarkCatacombsZharUnavailableIfNoLibrary(uint levelId)
    {
        if (NativePopulationForLevel(levelId)?.CatacombsQuests?.NoZharLibrary == true
            && Quests.TryGetValue(Zhar, out var quest))
            quest.Unavailable = true;
    }

    internal bool IsNativeCatacombsZhar(AuthoritativeCombatTarget target)
        => target.LevelId == 8
            && target.UniqueIdentity == ZharIdentity
            && target.NativeInitialization?.Binding is {
                NativeSlot: 4, NativeTypeId: Counselor, NativeUniqueId: ZharUnique,
            }
            && NativePopulationForLevel(8)?.CatacombsQuests is { NoZharLibrary: false }
            && NativeCampaign?.IsSelected(Zhar) == true;

    internal void SpawnCatacombsZharBook(AuthoritativePlayerState player, AuthoritativeCombatTarget target,
        IReadOnlyList<AuthoritativePlayerState> participants, Func<uint> allocateEntityId, DeterministicLegacyRandom random)
    {
        var runtime = cathedralItems!;
        var occupancy = BuildCathedralItemOccupancy(runtime.Profile, target.LevelId, participants);
        // Native CreateTypeItem(Misc, IMISC_BOOK) uses GetSuperItemSpace.
        var book = runtime.CreateShrineItem(target.LevelId, target.PositionX + 1, target.PositionY + 1,
            24, occupancy, allocateEntityId, random);
        if (book is not null)
            WorldItems.Add(book.EntityId, ToWorldItem(target.LevelId, book));
    }

    internal void SpawnCatacombsQuestItem(AuthoritativePlayerState player,
        IReadOnlyList<AuthoritativePlayerState> participants, uint levelId, int x, int y,
        int nativeItemIndex, int uniqueIndex, Func<uint> allocateEntityId, DeterministicLegacyRandom random,
        int generationDepth = 0)
    {
        var runtime = cathedralItems ?? throw new InvalidOperationException("Catacombs quests require native item owners.");
        ValidateCathedralItemProjection();
        var local = participants.Contains(player) ? participants : participants.Append(player).ToArray();
        if (HasNativeItemLevel(levelId)) {
            var occupancy = BuildCathedralItemOccupancy(runtime.Profile, levelId, local);
            var placement = runtime.CreateCatacombsQuestItem(levelId, x, y, nativeItemIndex, uniqueIndex,
                player, occupancy, allocateEntityId, random);
            if (placement is not null)
                WorldItems.Add(placement.EntityId, ToWorldItem(levelId, placement));
        } else {
            // Griswold uses SpawnUnique without exactPosition, before opening his shop.
            if (WorldItems.Values.Count(item => item.LevelId == levelId) >= AuthoritativeCathedralInitialItemGenerator.ActiveCapacity)
                return;
            var geometry = projectedLevels[levelId];
            var (playerRefs, monsterRefs) = BuildNativeActorRefs(levelId, local);
            var itemRefs = new int[112 * 112];
            foreach (var item in WorldItems.Values.Where(item => item.LevelId == levelId))
                itemRefs[item.PositionY * 112 + item.PositionX] = 1;
            var solid = new bool[112 * 112];
            for (var cell = 0; cell < solid.Length; cell++) {
                var (tileX, tileY) = (cell % 112, cell / 112);
                solid[cell] = !geometry.IsWalkable(tileX, tileY);
                // Native Town stores resident footprints in the monster grid used by ItemSpaceOk.
                if (IsNativeTownOccupied(levelId, tileX, tileY))
                    monsterRefs[cell] = 1;
            }
            var state = new AuthoritativeCathedralThemeItemWorldState(
                Enumerable.Range(0, 128).Select(_ => new AuthoritativeCathedralInitialItemState()).ToArray(),
                Enumerable.Range(0, 127).ToArray(), 0, itemRefs, playerRefs, monsterRefs, new int[112 * 112],
                solid, new bool[112 * 112], new bool[127], new bool[127], new HashSet<int>());
            var placement = AuthoritativeCathedralThemeItemWorldGenerator.PlaceCatacombsQuestUnique(state, x, y, 0, random, exact: false);
            if (placement.Succeeded) {
                var item = runtime.ProjectCatacombsQuestItem(0, allocateEntityId(), placement.X, placement.Y,
                    nativeItemIndex, uniqueIndex, generationDepth, player, random);
                AddWorldItem(ToWorldItem(levelId, item));
            }
        }
    }
}
