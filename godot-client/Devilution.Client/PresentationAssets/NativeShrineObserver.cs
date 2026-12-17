using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * OperateShrine's InitDiabloMsg for the local player only (the shrine functions return early for another player).
 * The snapshot does not name who operated a shrine, so a shrine counts as the local player's when it stops being
 * usable after this client asked to operate it on this level. Known gap: if the request is refused or never
 * reaches the shrine and another player then uses it while the request is pending, this client also shows it.
 */
internal sealed class NativeShrineObserver
{
    private readonly Dictionary<uint, (uint Level, bool Interactable)> shrines = [];
    private readonly HashSet<uint> requested = [];

    /** The local player queued OperateObjectRequested for this object. */
    internal void Requested(uint entityId) => requested.Add(entityId);

    internal void Clear()
    {
        shrines.Clear();
        requested.Clear();
    }

    /** The shrine types whose message the local player should see, in snapshot order. */
    internal List<int> Observe(uint playerLevel, IEnumerable<ObjectSnapshot> objects)
    {
        var operated = new List<int>();
        var seen = new HashSet<uint>();
        foreach (var shrine in objects) {
            if (shrine.NativeObjectId is not (59 or 60) || shrine.LevelId != playerLevel) continue;
            seen.Add(shrine.EntityId);
            if (shrines.TryGetValue(shrine.EntityId, out var before) && before.Level == shrine.LevelId
                && before.Interactable && !shrine.NativeShrineInteractable && requested.Remove(shrine.EntityId))
                operated.Add((int)shrine.NativeShrineType);
            shrines[shrine.EntityId] = (shrine.LevelId, shrine.NativeShrineInteractable);
        }
        foreach (var gone in shrines.Keys.Where(id => !seen.Contains(id)).ToArray()) shrines.Remove(gone);
        // A request for an object that is not a live shrine here (another level, a door, a used shrine) expires.
        requested.RemoveWhere(id => !shrines.TryGetValue(id, out var state) || !state.Interactable);
        return operated;
    }
}
