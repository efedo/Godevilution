using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Presentation only. Explicit destinations and the final stair step provide advance notice of a load. */
internal sealed class NativeMusicTravel
{
    private PendingTravel? pending;

    public bool Queue(Snapshot? snapshot, ulong sequence, Command command)
    {
        if (sequence == 0 || snapshot?.Players.FirstOrDefault() is not { } player) return false;
        var walk = command.MoveRequested;
        // A replacement/coalesced walk can change which stair (if any) is about to be used.
        var replaced = walk is not null && pending is { Walking: true };
        if (replaced) pending = null;

        uint? destination = null;
        if (walk is not null && player is { CurrentAction: null, CombatMode: PlayerCombatMode.Stand }) {
            var x = walk.TargetCell ? walk.TargetX : (long)player.PositionX + walk.DirectionX;
            var y = walk.TargetCell ? walk.TargetY : (long)player.PositionY + walk.DirectionY;
            if (Math.Max(Math.Abs(x - player.PositionX), Math.Abs(y - player.PositionY)) == 1
                && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue)
                destination = StairDestination(snapshot, player.LevelId, (int)x, (int)y);
        } else if (command.UsePortalRequested is { } use) {
            foreach (var portal in snapshot.Portals) {
                if (portal.PortalId != use.PortalId || !AuthoritativeInteractionRange.IsAtPortalEndpoint(player, portal)) continue;
                destination = portal.SourceLevelId == player.LevelId ? portal.DestinationLevelId : portal.SourceLevelId;
                break;
            }
        } else if (command.RestartTownRequested is not null) {
            destination = 0;
        }

        if (destination is not { } next || !NativeMusicScene.ChangesFamily((int)player.LevelId, (int)next)) return replaced;
        pending = new(sequence, player.EntityId, player.LevelId, (int)next, walk is not null, AppliedTick: null);
        return true;
    }

    public void Complete(CommandResult receipt, bool retryPending)
    {
        if (pending is not { } travel || travel.Sequence != receipt.ClientSequence || retryPending) return;
        pending = AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)
            ? travel with { AppliedTick = receipt.AppliedTick } : null;
    }

    public void Retry(ulong previous, ulong next)
    {
        if (pending is { } travel && travel.Sequence == previous)
            pending = travel with { Sequence = next };
    }

    public int? Destination(Snapshot? snapshot, bool connected)
    {
        if (!connected || snapshot?.Players.FirstOrDefault() is not { } player) {
            Clear();
            return null;
        }

        if (pending is { } travel) {
            if (travel.Actor == player.EntityId && travel.SourceLevel == player.LevelId
                && (travel.AppliedTick is not { } applied || snapshot.Tick < applied
                    || (travel.Walking && player.Life > 0
                        && (player.CurrentAction?.Kind == PlayerActionKind.Move || player.NativeWalkPathPending))))
                return travel.DestinationLevel;
            Clear();
        }

        if (player is not { CurrentAction.Kind: PlayerActionKind.Move, NativeWalkPathPending: false }) return null;
        var tile = AuthoritativePlayerPositionProjection.Resolve(player);
        return StairDestination(snapshot, player.LevelId, tile.X, tile.Y) is { } next ? (int)next : null;
    }

    public void Clear() => pending = null;

    internal static uint? StairDestination(Snapshot snapshot, uint level, int x, int y)
    {
        // Native ProcessTownPortal precedes CheckTriggers on a shared tile. It requires explicit portal use here.
        foreach (var portal in snapshot.Portals)
            if (portal is { OwnerEntityId: > 0, RemainingTicks: > 0, Bidirectional: true, SourceLevelId: > 0, DestinationLevelId: 0 }
                && AuthoritativePortalPresentation.Resolve(portal, level) is { } endpoint && endpoint.X == x && endpoint.Y == y)
                return null;

        var geometry = snapshot.LevelGeometry.FirstOrDefault(geometry => geometry.LevelId == level);
        if (geometry is null) return null;
        WarpTriggerSnapshot? first = null;
        foreach (var warp in geometry.WarpTriggers) {
            if (warp.Available && warp.TriggerX == x && warp.TriggerY == y && (first is null || warp.WarpId < first.WarpId))
                first = warp;
        }
        return first?.TargetLevelId;
    }

    private readonly record struct PendingTravel(ulong Sequence, uint Actor, uint SourceLevel, int DestinationLevel,
        bool Walking, ulong? AppliedTick);
}
