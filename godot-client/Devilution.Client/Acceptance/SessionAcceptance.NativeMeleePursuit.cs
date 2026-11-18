using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task<MonsterSnapshot> FindNativeMeleeTargetAsync(Main main, uint levelId, int maximumMoves,
        uint? preferredTarget, NativeMeleePursuit? pursuit)
    {
        pursuit ??= new NativeMeleePursuit(main.ObservedIdentity?.TickRateHz ?? 20, preferredTarget);
        for (var movement = 0; movement < maximumMoves; movement++) {
            if (NativeCavesCombatRecovery.SupportsLevel(levelId)) await UseNativeHealingPotionIfNeeded(main);
            var snapshot = main.ObservedSnapshot!;
            var player = snapshot.Players.Single();
            Require(player.Life > 0 && player.LevelId == levelId, $"Native melee pursuit left its living L{levelId} context.");
            var decision = PlanNativeMeleePursuit(main, snapshot, player, pursuit);
            if (decision is null) {
                if (pursuit.LastSearchExhausted) throw new NativeMeleeChaseBudgetException("All reachable native melee targets exhausted their bounded chases.");
                throw new InvalidOperationException("No ordinary walk path reaches a native melee target.");
            }
            if (decision.Attack) return decision.Target;
            bool AttackOrWalkBoundary(Snapshot current)
            {
                var now = current.Players.Single();
                Require(now.Life > 0 && now.LevelId == levelId, "Native melee pursuit lost its living floor context.");
                return AuthoritativePlayerSettlement.IsSettled(now, main.ObservedPendingCommandCount) || current.Monsters.Any(target => target.Alive && !target.IsPlayerMinion && target.LevelId == levelId
                    && pursuit.AcceptsAttackBoundary(target.EntityId)
                    && NativeDistance(now.PositionX, now.PositionY, target.PositionX, target.PositionY) <= 1
                    && AuthoritativeTargetSelector.SelectCombatTarget(current, now.EntityId, target.PositionX, target.PositionY) == target.EntityId);
            }
            if (player.CurrentAction is { Kind: PlayerActionKind.Move }) {
                if (NativeCavesCombatRecovery.SupportsLevel(levelId))
                    await WaitForNativeDeepCombatAsync(main, "Native melee pursuit walk or attack boundary", reached: AttackOrWalkBoundary);
                else
                    await Until(() => AttackOrWalkBoundary(main.ObservedSnapshot!),
                        "Native melee pursuit did not reach the next walk or attack boundary.", stageSeconds: 10);
                continue;
            }
            var step = decision.Step!.Value;
            var sequence = main.ObservedLastQueuedSequence;
            await Click(main.ObservedTileScreenPosition(step.X, step.Y), walk: true);
            if (NativeCavesCombatRecovery.SupportsLevel(levelId)) {
                var receipt = await WaitForNativeDeepCombatAsync(main, "Native melee pursuit step", sequence + 1, AttackOrWalkBoundary);
                Require(receipt is not null && Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt),
                    $"Native melee pursuit: {receipt?.Status}/{receipt?.RejectReason}.");
            } else await Until(() => {
                var current = main.ObservedSnapshot!;
                Require(current.Players.Single().Life > 0, $"Native melee pursuit: the character died at tick {current.Tick}.");
                if (main.ObservedCommandResult is not { } result || result.ClientSequence <= sequence
                    || !AcceptanceCommandBoundary.HasLatestAppliedReceipt(current.Tick, result, main.ObservedLastQueuedSequence)) return false;
                Require(main.ObservedCommandWasApplied, $"Native melee pursuit: {result.Status}/{result.RejectReason}.");
                var now = current.Players.Single();
                // Queue a real right-click attack as soon as a diagonal/cardinal target is adjacent, even before the walk ends.
                return Settled(main) || current.Monsters.Any(monster => monster.Alive && !monster.IsPlayerMinion && monster.LevelId == levelId
                    && pursuit.AcceptsAttackBoundary(monster.EntityId)
                    && NativeDistance(now.PositionX, now.PositionY, monster.PositionX, monster.PositionY) <= 1
                    && AuthoritativeTargetSelector.SelectCombatTarget(current, now.EntityId, monster.PositionX, monster.PositionY) == monster.EntityId);
            }, "Native melee pursuit step did not reach its receipt or an attack boundary.", stageSeconds: 10);
            pursuit.Stepped(decision.Target.EntityId);
            await UseNativeHealingPotionIfNeeded(main);
        }
        throw new NativeMeleeChaseBudgetException($"Native melee pursuit exceeded {maximumMoves} settled steps.");
    }

    private static NativeMeleePursuit.Decision? PlanNativeMeleePursuit(Main main, Snapshot snapshot,
        PlayerSnapshot player, NativeMeleePursuit pursuit)
    {
        var geometry = DepthGeometry(main, player.LevelId);
        var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        bool Attackable(MonsterSnapshot target) => NativeDistance(player.PositionX, player.PositionY, target.PositionX, target.PositionY) <= 1
            && AuthoritativeTargetSelector.SelectCombatTarget(snapshot, player.EntityId, target.PositionX, target.PositionY) == target.EntityId;
        return pursuit.Choose(snapshot, player, geometry, Open, Attackable);
    }
}
