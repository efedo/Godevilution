namespace Devilution.Client.PresentationAssets;

/**
 * The native player id (0-3) of every player in the game, shared by the automap colours, the talk panel's send
 * toggles and the party portraits. It is computed over all players (hostile ones included) in entity order, never
 * local-first, so every client gives a player the same id: each takes (entity id - 1) mod 4, or the first free id
 * when that is taken. A player keeps its id while others join or leave, unless it had to fall back.
 */
internal static class NativePlayerIds
{
    internal const int MaximumPlayers = 4;

    internal static int Preferred(uint entityId) => entityId == 0 ? 0 : (int)((entityId - 1) % MaximumPlayers);

    /** The id of each entity; entities past the fourth get none. */
    internal static Dictionary<uint, int> Assign(IEnumerable<uint> entityIds)
    {
        var taken = new bool[MaximumPlayers];
        var ids = new Dictionary<uint, int>();
        foreach (var entity in entityIds.Distinct().Order()) {
            var id = Preferred(entity);
            if (taken[id]) id = Array.IndexOf(taken, false);
            if (id < 0) continue;
            taken[id] = true;
            ids[entity] = id;
        }
        return ids;
    }
}
