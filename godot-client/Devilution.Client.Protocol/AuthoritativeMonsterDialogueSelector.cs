using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/** Resolves a visible server-authored unique-monster dialogue target. */
public readonly record struct AuthoritativeMonsterDialogueTarget(
    uint QuestId,
    uint MonsterEntityId);

public static class AuthoritativeMonsterDialogueSelector
{
    /** Controller secondary interaction can select an adjacent quest monster as well as objects. */
    public static (ClientPosition Tile, AuthoritativeMonsterDialogueTarget Dialogue)? SelectAdjacent(Snapshot snapshot, PlayerSnapshot player)
    {
        // The existing controller interaction search uses this same one-cell neighbourhood.
        for (var y = player.PositionY - 1; y <= player.PositionY + 1; y++)
        for (var x = player.PositionX - 1; x <= player.PositionX + 1; x++)
            if (Select(snapshot, player.EntityId, x, y) is { } dialogue)
                return (new ClientPosition(x, y), dialogue);
        return null;
    }

    public static AuthoritativeMonsterDialogueTarget? Select(
        Snapshot? snapshot,
        uint localPlayerEntityId,
        int targetX,
        int targetY)
    {
        if (snapshot is null)
            return null;

        var localPlayer = snapshot.Players.FirstOrDefault(
            player => player.EntityId == localPlayerEntityId)
            ?? snapshot.Players.FirstOrDefault();
        if (localPlayer is null)
            return null;

        var geometry = snapshot.LevelGeometry.FirstOrDefault(level => level.LevelId == localPlayer.LevelId);
        var lightRadius = localPlayer.LightRadius is >= 2 and <= 15
            ? localPlayer.LightRadius
            : 10;
        var monster = snapshot.Monsters
            .Where(candidate => candidate.EntityId != 0
                && candidate.IsUnique
                && candidate.DialogueMessageId != 0
                && AuthoritativeMonsterPresentationVisibility.IsVisible(
                    candidate,
                    localPlayer.LevelId,
                    geometry,
                    localPlayer.PositionX,
                    localPlayer.PositionY,
                    lightRadius)
                && AuthoritativeMonsterPositionProjection.IsAt(candidate, targetX, targetY))
            .OrderBy(candidate => candidate.EntityId)
            .FirstOrDefault();
        if (monster is null || string.IsNullOrEmpty(monster.UniqueIdentity))
            return null;

        var quest = snapshot.Quests
            .Where(candidate => !candidate.Completed
                && !candidate.Unavailable
                && AuthoritativeLevelVisibility.IsVisible(candidate.LevelId, localPlayer.LevelId)
                && string.Equals(
                    candidate.CompletionUniqueIdentity,
                    monster.UniqueIdentity,
                    StringComparison.Ordinal))
            .OrderBy(candidate => candidate.QuestId)
            .FirstOrDefault();
        return quest is null
            ? null
            : new AuthoritativeMonsterDialogueTarget(quest.QuestId, monster.EntityId);
    }

}
