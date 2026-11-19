using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeLoadObservation(NativeLoadRoute? Pending, NativeLoadRoute? Admitted, bool Acknowledged = false);

/// Classifies visible trigger tiles and receipt-correlated requests. Only a snapshot can finish a load.
internal sealed class NativeScreenTravel
{
    private uint? level;
    private Pending? command;
    private NativeLoadRoute? walking;

    public void Queue(Snapshot? snapshot, ulong sequence, Command input)
    {
        if (sequence == 0 || snapshot?.Players.FirstOrDefault() is not { } player) return;
        var source = player.LevelId;
        NativeLoadRoute? route = null;
        if (input.MoveRequested is { } move) {
            command = null; // A new walk may replace a walk toward a stair.
            var origin = AuthoritativePlayerPositionProjection.Resolve(player);
            var x = move.TargetCell ? (long)move.TargetX : (long)origin.X + move.DirectionX;
            var y = move.TargetCell ? (long)move.TargetY : (long)origin.Y + move.DirectionY;
            if (Math.Max(Math.Abs(x - origin.X), Math.Abs(y - origin.Y)) == 1
                && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue)
                route = Stair(snapshot, source, (int)x, (int)y);
        } else if (input.UsePortalRequested is { } use) {
            foreach (var portal in snapshot.Portals) {
                if (portal.PortalId != use.PortalId || !AuthoritativeInteractionRange.IsAtPortalEndpoint(player, portal)) continue;
                var destination = portal.SourceLevelId == source ? portal.DestinationLevelId : portal.SourceLevelId;
                route = new(NativeLoadKind.Portal, source, destination);
                break;
            }
        } else if (input.RestartTownRequested is not null) {
            route = new(NativeLoadKind.RestartTown, source, 0);
        }
        if (route is { } selected && selected.Destination != source)
            command = new(sequence, player.EntityId, selected, input.MoveRequested is not null);
    }

    public void Complete(CommandResult receipt, bool retryPending)
    {
        if (command is not { } pending || pending.Sequence != receipt.ClientSequence || retryPending) return;
        command = AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)
            ? pending with { AppliedTick = receipt.AppliedTick } : null;
    }

    public void Retry(ulong from, ulong to)
    {
        if (command is { } pending && pending.Sequence == from)
            command = pending with { Sequence = to };
    }

    public NativeLoadObservation Observe(Snapshot? snapshot, bool joining, bool connected = true)
    {
        if (snapshot?.Players.FirstOrDefault() is not { } player) {
            level = null;
            command = null;
            walking = null;
            return joining ? new(NativeLoadRoute.Start, null) : default;
        }

        if (!connected) {
            command = null;
            walking = null;
            return default;
        }
        var source = level;
        level = player.LevelId;
        if (source is null || source != level) {
            var observed = command?.Route ?? walking;
            var result = source is not { } previous ? NativeLoadRoute.Start
                : observed is { } route && route.Source == previous && route.Destination == player.LevelId
                    ? route : NativeLoadRoute.ForStairs(previous, player.LevelId);
            command = null;
            walking = null;
            return new(null, result, true);
        }

        var inWalk = player is { CurrentAction.Kind: PlayerActionKind.Move, Life: > 0 };
        if (command is { } pending) {
            if (pending.Actor == player.EntityId && (pending.AppliedTick is not { } at
                || snapshot.Tick < at || pending.Walk && (inWalk || player.NativeWalkPathPending)))
                return new(pending.Route, null, pending.AppliedTick.HasValue);
            command = null;
        }
        walking = null;
        if (inWalk && !player.NativeWalkPathPending) {
            var tile = AuthoritativePlayerPositionProjection.Resolve(player);
            if (tile.X != player.PositionX || tile.Y != player.PositionY)
                walking = Stair(snapshot, player.LevelId, tile.X, tile.Y);
        }
        return new(walking, null, walking.HasValue);
    }

    private static NativeLoadRoute? Stair(Snapshot snapshot, uint level, int x, int y)
        => NativeMusicTravel.StairDestination(snapshot, level, x, y) is { } target && target != level
           ? NativeLoadRoute.ForStairs(level, target) : null;

    private readonly record struct Pending(ulong Sequence, uint Actor, NativeLoadRoute Route, bool Walk, ulong? AppliedTick = null);
}
