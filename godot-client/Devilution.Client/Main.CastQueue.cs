using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * destAction for a human cast (OnSpellTile, CheckNewPath): a walking hero drops the rest of his path, finishes the step
 * and then casts; a hero still in another action casts when it ends. The host refuses a cast from a busy hero, so the
 * cast waits here. Any new action replaces it, and scripted runs do not use it.
 */
public partial class Main
{
    private sealed record WaitingCast(CastRequested Cast, uint Level, int Stops = 0, bool Refused = false);
    // A stop that comes too late is tried again; after these the hero finishes his walk first.
    private const int MaximumPathStops = 3;
    private WaitingCast? waitingCast, sentCast;
    private ulong sentCastSequence, pathStopSequence;
    // The tick the host answered the last stop at: only a snapshot from then on shows what it did.
    private ulong pathStopTick;

    /** A new action replaces the cast, the waiting one and one the host has yet to answer. */
    private void ObserveQueuedAction(Command command)
    {
        if (NativeSpellCursor.ReplacesAction(command.IntentCase)) ForgetCast();
    }

    private void ForgetCast()
    {
        waitingCast = sentCast = null;
        sentCastSequence = pathStopSequence = pathStopTick = 0;
    }

    /** The host refused the command as too late and the client sent it again under a new number. */
    private void ObserveCastRetry(ulong previous, ulong next)
    {
        if (previous == 0) return;
        if (sentCastSequence == previous) sentCastSequence = next;
        if (pathStopSequence == previous) pathStopSequence = next;
    }

    private void SendCast(PlayerSnapshot player, CastRequested cast)
    {
        // The cast replaces whatever the hero was told to do.
        heldMouseWalk = false;
        heldEntityAttack.Release();
        CancelTravel("Travel cancelled by a spell.");
        waitingCast = new(cast, player.LevelId);
        SubmitWaitingCast(player);
    }

    /** Once a frame. */
    private void UpdateWaitingCast()
    {
        if (waitingCast is not { } waiting) return;
        if (!PlayConnected || model.Snapshot?.Players.FirstOrDefault() is not { Life: > 0 } player || player.LevelId != waiting.Level) {
            ForgetCast();
            return;
        }
        if (PendingCommands == 0) SubmitWaitingCast(player);
    }

    private void SubmitWaitingCast(PlayerSnapshot player)
    {
        var waiting = waitingCast!;
        if (NativeSpellCursor.CanAct(player, model.CurrentTick) && !player.NativeWalkPathPending) {
            waitingCast = null;
            sentCastSequence = Queue(new Command { CastRequested = AimForHost(player, waiting.Cast) });
            sentCast = waiting;
        } else if (PathStopDue(player, waiting)) {
            // clearPath: a walk to the tile he is stepping onto.
            var next = AuthoritativePlayerPositionProjection.Resolve(player);
            var stop = Queue(new Command { MoveRequested = new() { TargetCell = true, TargetX = next.X, TargetY = next.Y } });
            waitingCast = waiting with { Stops = waiting.Stops + 1 };
            pathStopSequence = stop;
        }
    }

    /**
     * The stop names the tile of the step in this snapshot, so it must reach the host before the next step begins:
     * from there the same tile would be a walk back. The host ends a step before it runs that tick's commands, so its
     * end tick is still in time; one tick is left for the estimate, which holds the clock, the round trip and the lead.
     * Too close to the end, the next step's snapshot decides.
     */
    private bool PathStopDue(PlayerSnapshot player, WaitingCast waiting)
        => player.NativeWalkPathPending && PathsToCells && waiting.Stops < MaximumPathStops
            && pathStopSequence == 0 && model.CurrentTick >= pathStopTick
            && (player.CurrentAction?.EndTick ?? player.CombatModeEndTick) is var end && NextCommandTick < end;

    private CastRequested AimForHost(PlayerSnapshot player, CastRequested cast)
    {
        if (world is null || !NativeSpellAim.AnyTile(NativeSpellIds.ToNative(cast.SpellId, cast.Source))) return cast;
        var at = AuthoritativePlayerPositionProjection.Resolve(player);
        (cast.TargetX, cast.TargetY) = NativeSpellAim.Reach((at.X, at.Y), (cast.TargetX, cast.TargetY), world.IsOnLevel, world.IsMissileBlocked);
        return cast;
    }

    /**
     * A refusal that only means the hero was busy keeps the held button repeating and lets one lost cast wait for him;
     * any other refusal ends the repeat.
     */
    private void ObserveCastResult(CommandResult result)
    {
        if (result.ClientSequence == 0 || result.Status == CommandStatus.Rescheduled) return;
        if (result.ClientSequence == pathStopSequence) (pathStopSequence, pathStopTick) = (0, result.AppliedTick);
        if (result.ClientSequence != sentCastSequence) return;
        sentCastSequence = 0;
        if (AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(result)) return;
        if (result.RejectReason is not (CommandRejectReason.NotAllowed or CommandRejectReason.TooLate)) heldSpell = NativeHeldSpell.None;
        else if (heldSpell == NativeHeldSpell.None && waitingCast is null && sentCast is { Refused: false } lost)
            waitingCast = lost with { Refused = true, Stops = 0 };
    }
}
