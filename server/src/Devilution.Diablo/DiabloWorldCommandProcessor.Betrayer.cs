using Devilution.Domain;
using Devilution.Domain.Inventory;
using static Devilution.Diablo.AuthoritativeBetrayer;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    // towners.cpp TalkToStoryteller. Cain takes the actual staff in SP and only logs the MP encounter.
    private DiabloWorldIntentResult? TalkToCainAboutBetrayer(AuthoritativePlayerState player)
    {
        if (world.NativeBetrayerQuest is not { } quest) return null;
        if (quest is { Completed: true, Variable1: 7 }) {
            quest.Variable1 = 8;
            var diablo = world.Quests[DiabloQuestId];
            diablo.Logged = true;
            return QuestSpeech(player, 0, diablo, CainCompletion);
        }
        if (world.NativeCampaign!.Mode == NativeQuestMode.Multiplayer) {
            if (!quest.Active || quest.Logged) return null;
        } else {
            if (quest.Active || quest.Completed) return null;
            var index = player.Inventory.FindIndex(item => item.State.StableItemId == StaffStableId
                && item.State.ItemIndex == StaffIndex);
            if (index < 0) return null;
            InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, index);
            player.Inventory.RemoveAt(index);
            quest.Active = true;
            quest.Variable1 = 2;
        }
        quest.Logged = true;
        quest.MessageId = CainIntroduction;
        return QuestSpeech(player, 0, quest, CainIntroduction);
    }

    // objects.cpp OperateLazStand disables selection before GetSuperItemLoc.
    // Preview placement with that state and commit it with the staff drop.
    private DiabloWorldIntentResult OperateLazarusStand(AuthoritativePlayerState player, AuthoritativeWorldObject stand,
        IReadOnlyList<AuthoritativePlayerState> players, bool applyEffects)
    {
        if (!world.HasWorldItemCapacity(stand.LevelId)) return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var loot = world.PrepareBetrayerStaff(stand, player, players, random.State);
        if (!loot.Loot.PlacementSucceeded) return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (applyEffects) {
            stand.Activated = true;
            stand.AnimationFrame++;
            random.Restore(world.CommitCathedralDeathLoot(loot, () => AllocateWorldItemEntityId(players)));
        }
        return DiabloWorldIntentResult.Accepted;
    }

    // objects.cpp OperateBook: each book requires its own circle, and phases to its alcove.
    private DiabloWorldIntentResult OperateBetrayerBook(AuthoritativePlayerState player, AuthoritativeWorldObject book,
        IReadOnlyList<AuthoritativePlayerState> players, bool applyEffects)
    {
        if ((book.PositionX, book.PositionY) is not ((26, 45) or (45, 46))
            || (player.PositionX, player.PositionY) != (book.PositionX, book.PositionY + 1))
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (applyEffects) {
            var destination = book.PositionX == 26 ? (X: 27, Y: 29) : (X: 43, Y: 29);
            SpawnVilePhasing(player, players, destination.X, destination.Y);
            book.Activated = true;
            book.AnimationFrame++;
            world.RefreshSetLevel(book.LevelId);
        }
        return DiabloWorldIntentResult.Accepted;
    }

    // objects.cpp ProcessObjects/UpdateCircle. Each book charges the middle
    // circle; ProcessObjects also sees a player who arrived by teleporting.
    internal void AdvanceBetrayerCircles(IReadOnlyList<AuthoritativePlayerState> players)
    {
        const uint lair = NativeSetLevelPresentation.BetrayerLevelId;
        if (world.NativeSetLevel(lair) is not { } level || !players.Any(player => player.LevelId == lair))
            return;
        foreach (var origin in level.Objects) {
            if (origin.NativeObjectId is not (84 or 85)) continue;
            var circle = world.Objects[origin.EntityId];
            var occupant = players.FirstOrDefault(player => player.Life > 0 && player.LevelId == lair
                && player.PositionX == circle.PositionX && player.PositionY == circle.PositionY);
            circle.AnimationFrame = (circle.NativeObjectId == 84 ? 1 : 3) + (occupant is null ? 0 : 1);
            if (occupant is null || (circle.PositionX, circle.PositionY) != (35, 36)
                || world.NativeBetrayerQuest is not { Variable1: >= 3 } quest
                || level.Objects.Count(value => value.NativeObjectId == 25 && world.Objects[value.EntityId].Activated) != 2)
                continue;
            if (quest.Variable1 == 3) {
                quest.Variable1 = 4;
                world.RefreshSetLevel(lair);
            }
            SpawnVilePhasing(occupant, players, 35, 46);
            occupant.CurrentAction = null;
            occupant.NativeWalkPath = null;
            occupant.FacingDirection = DiabloPlayerDirection.South;
            occupant.CombatMode = DiabloPlayerCombatMode.Stand;
            occupant.CombatModeEndTick = 0;
        }
    }

    // missiles.cpp AddPhasing(TARGET_BOTH)/UpdateVileMissPos: use the destination
    // tile, with a row-major square search for a free arrival if it is occupied.
    private void SpawnVilePhasing(AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> players,
        int x, int y)
    {
        var destination = (X: x, Y: y);
        if (!Available(x, y)) {
            for (var radius = 1; radius < 50; radius++)
                for (var yy = y - radius; yy <= y + radius; yy++)
                    for (var xx = x - radius; xx <= x + radius; xx++)
                        if (Available(xx, yy)) {
                            destination = (xx, yy);
                            goto PlaceMissile;
                        }
        }
    PlaceMissile:
        var spell = spells!.Definitions.Single(value => value.SpellId == 10); // Phasing
        SpawnObjectPhasing(player, spell, AllocateAuthoredProjectileEntityId(), player.EntityId,
            destination.X, destination.Y, destination.X, destination.Y);

        bool Available(int tx, int ty) => world.IsWalkable(player.LevelId, tx, ty)
            && !world.IsOccupied(player.LevelId, tx, ty, players, player.EntityId);
    }

    // quests.cpp ResyncMPQuests/CheckQuests. The lair uses the same warp machinery as the other set maps.
    private void ResyncBetrayerOnArrival(uint levelId)
    {
        if (world.NativeBetrayerQuest is not { } quest) return;
        if (world.NativeCampaign!.Mode == NativeQuestMode.Multiplayer && levelId is 14 or 15 && !quest.Completed) {
            quest.Active = true;
            if (levelId == 15 && quest.Variable1 == 2) quest.Variable1 = 3;
        } else if (levelId == NativeSetLevelPresentation.BetrayerLevelId) {
            quest.Variable2 = quest.Completed ? 4 : 3;
            if (quest.Variable1 >= 4) world.RefreshSetLevel(levelId, resync: true);
        } else if (levelId == 15 && (quest.Active || quest.Completed)) {
            quest.Variable2 = 1;
            if (quest.Variable1 == 2) quest.Variable1 = 3;
        }
    }
}
