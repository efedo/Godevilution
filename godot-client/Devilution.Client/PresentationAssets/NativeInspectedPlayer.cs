using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * players.cpp InspectPlayer for the panels. The host sends another player's equipment only while it is on this level;
 * after that the last state seen stays, until the player leaves the game (multi.cpp DeactivatePlayer).
 */
internal sealed class NativeInspectedPlayer
{
    private readonly Dictionary<uint, PlayerSnapshot> seen = [];
    private uint entityId;

    /** The inspected player, or null while the panels show the local one. */
    internal PlayerSnapshot? Player => entityId != 0 ? seen.GetValueOrDefault(entityId) : null;

    /** Every player in the game in native player order, with the local one. */
    internal static IReadOnlyList<(uint EntityId, string Name)> Roster(Snapshot? snapshot)
    {
        if (snapshot is null) return [];
        var players = snapshot.Players.Select(player => (player.EntityId, Name: player.CharacterName))
            .Concat(snapshot.PlayerRoster.Select(entry => (entry.EntityId, Name: entry.CharacterName)))
            .Where(player => player.Name.Length != 0).DistinctBy(player => player.EntityId).ToArray();
        var ids = NativePlayerIds.Assign(players.Select(player => player.EntityId));
        return players.OrderBy(player => ids.GetValueOrDefault(player.EntityId, NativePlayerIds.MaximumPlayers)).ToArray();
    }

    internal void Observe(Snapshot? snapshot)
    {
        if (snapshot is null || snapshot.Players.Count == 0) {
            seen.Clear();
            entityId = 0;
            return;
        }
        foreach (var other in snapshot.Players.Skip(1)) seen[other.EntityId] = other;
        foreach (var gone in seen.Keys.Where(id => snapshot.Players.All(player => player.EntityId != id)
            && snapshot.PlayerRoster.All(entry => entry.EntityId != id)).ToArray()) seen.Remove(gone);
        if (!seen.ContainsKey(entityId)) entityId = 0;
    }

    /** False when the player's equipment has never been seen. */
    internal bool CanInspect(uint target, uint localEntityId) => target == localEntityId || seen.ContainsKey(target);

    /** Selecting the local player ends the inspection. */
    internal void Inspect(uint target, uint localEntityId)
        => entityId = target != localEntityId && CanInspect(target, localEntityId) ? target : 0;

    internal bool Stop()
    {
        var inspecting = Player is not null;
        entityId = 0;
        return inspecting;
    }
}
