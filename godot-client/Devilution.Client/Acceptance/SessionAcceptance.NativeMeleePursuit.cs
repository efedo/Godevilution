using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task<MonsterSnapshot> FindNativeMeleeTargetAsync(Main main, uint levelId, int maximumMoves,
        uint? preferredTarget, NativeMeleePursuit? pursuit)
    {
        pursuit ??= new NativeMeleePursuit(main.ObservedIdentity?.TickRateHz ?? 20, preferredTarget);
        var nativePath = NativeCavesCombatRecovery.SupportsLevel(levelId);
        var initial = nativePath ? main.ObservedSnapshot! : null;
        var healingBudget = initial is not null
            ? nativeCavesCombatRecovery.ClearingBudget(initial, initial.Players.Single(), NativeHealingSupply(initial.Players.Single())) : null;
        void CheckHealingBudget()
        {
            if (healingBudget is null) return;
            var current = main.ObservedSnapshot!;
            if (healingBudget?.Exhausted(current, NativeHealingSupply(current.Players.Single())) == true)
                throw new NativeWarriorRetreatException($"native melee pursuit spent {healingBudget.Spent} potions without damage or a kill; "
                    + DescribeNativeWarriorSurroundings(main));
        }
        bool Withdraw(Snapshot current, bool attackAvailable)
        {
            if (!nativePath) return false;
            var actor = current.Players.Single();
            var geometry = DepthGeometryFromSnapshot(current, actor.LevelId);
            var ranged = current.Monsters.Count(monster => NativeMeleePursuit.IsRanged(monster)
                && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, actor.LevelId, geometry,
                    actor.PositionX, actor.PositionY, actor.LightRadius));
            return NativeMeleePursuit.ShouldWithdraw(actor, NativeHealingSupply(actor), ranged, attackAvailable);
        }
        async Task WithdrawIfUnsafe(Snapshot current, bool attackAvailable)
        {
            if (!Withdraw(current, attackAvailable)) return;
            await CancelNativeCavesRouteAsync(main, null);
            throw new NativeWarriorRetreatException("unsafe low-supply native melee pursuit; " + DescribeNativeWarriorSurroundings(main));
        }
        try {
            var chaseMoves = 0;
            var hardBoundaryLimit = nativePath ? maximumMoves + 2 * NativeMeleePursuit.MaximumExplorationSteps : maximumMoves;
            for (var boundaryPass = 0; boundaryPass < hardBoundaryLimit; boundaryPass++) {
                CheckHealingBudget();
                RequireNativeHellEscapeReserve(main);
                if (nativePath) {
                    await UseNativeHealingPotionIfNeeded(main);
                    CheckHealingBudget();
                }
                var snapshot = main.ObservedSnapshot!;
                var player = snapshot.Players.Single();
                Require(player.Life > 0 && player.LevelId == levelId, $"Native melee pursuit left its living L{levelId} context.");
                var area = ((Godot.Control)main.FindChild("WorldArea", true, false)).GetGlobalRect();
                var decision = PlanNativeMeleePursuit(main, snapshot, player, pursuit);
                (int X, int Y)? exploration = null;
                if (decision is null) {
                    if (pursuit.LastSearchExhausted) throw new NativeMeleeChaseBudgetException("All reachable native melee targets exhausted their bounded chases.");
                    if (nativePath) exploration = pursuit.Explore(snapshot, player, DepthGeometry(main, levelId),
                        cell => area.HasPoint(main.ObservedTileScreenPosition(cell.X, cell.Y)));
                    if (exploration is null)
                        throw new InvalidOperationException($"Native L{levelId} directed exploration exhausted reachable frontiers or visible waypoints "
                            + $"at ({player.PositionX},{player.PositionY}); {pursuit.ExplorationProgress}.");
                }
                if (decision is { Attack: true }) return decision.Target;
                if (decision is not null && chaseMoves >= maximumMoves)
                    throw new NativeMeleeChaseBudgetException($"Native melee pursuit exceeded {maximumMoves} chase commands.");
                await WithdrawIfUnsafe(snapshot, attackAvailable: false);
                bool AttackOrWalkBoundary(Snapshot current)
                {
                    var now = current.Players.Single();
                    Require(now.Life > 0 && now.LevelId == levelId, "Native melee pursuit lost its living floor context.");
                    if (exploration is not null) pursuit.ObserveMap(current, now, DepthGeometryFromSnapshot(current, now.LevelId));
                    var attackAvailable = current.Monsters.Any(target => target.Alive && !target.IsPlayerMinion && target.LevelId == levelId
                        && pursuit.AcceptsAttackBoundary(target.EntityId)
                        && NativeDistance(now.PositionX, now.PositionY, target.PositionX, target.PositionY) <= 1
                        && AuthoritativeTargetSelector.SelectCombatTarget(current, now.EntityId, target.PositionX, target.PositionY) == target.EntityId);
                    return AuthoritativePlayerSettlement.IsSettled(now, main.ObservedPendingCommandCount) || attackAvailable || Withdraw(current, attackAvailable);
                }
                if (player.CurrentAction is { Kind: PlayerActionKind.Move }) {
                    if (NativeCavesCombatRecovery.SupportsLevel(levelId))
                        await WaitForNativeDeepCombatAsync(main, "Native melee pursuit walk or attack boundary", reached: AttackOrWalkBoundary, afterHealing: CheckHealingBudget);
                    else
                        await Until(() => AttackOrWalkBoundary(main.ObservedSnapshot!),
                            "Native melee pursuit did not reach the next walk or attack boundary.", stageSeconds: 10);
                    if (nativePath) {
                        var boundary = main.ObservedSnapshot!;
                        await WithdrawIfUnsafe(boundary, attackAvailable: PlanNativeMeleePursuit(main,
                            boundary, boundary.Players.Single(), pursuit) is { Attack: true });
                    }
                    await Frame();
                    continue;
                }
                var step = exploration ?? decision!.ClickPoint(cell => area.HasPoint(main.ObservedTileScreenPosition(cell.X, cell.Y)));
                Require(area.HasPoint(main.ObservedTileScreenPosition(step.X, step.Y)), "The native melee exploration step left the world controls.");
                if (exploration is not null)
                    Godot.GD.Print($"Native L{levelId} melee search: exploring from ({player.PositionX},{player.PositionY}) to ({step.X},{step.Y}); {pursuit.ExplorationProgress}.");
                var sequence = main.ObservedLastQueuedSequence;
                await Click(main.ObservedTileScreenPosition(step.X, step.Y), walk: true);
                if (NativeCavesCombatRecovery.SupportsLevel(levelId)) {
                    var receipt = await WaitForNativeDeepCombatAsync(main, "Native melee pursuit step", sequence + 1, AttackOrWalkBoundary, afterHealing: CheckHealingBudget);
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
                if (nativePath) {
                    var afterStep = main.ObservedSnapshot!;
                    await WithdrawIfUnsafe(afterStep, attackAvailable: PlanNativeMeleePursuit(main, afterStep, afterStep.Players.Single(), pursuit) is { Attack: true });
                }
                if (decision is not null) { chaseMoves++; pursuit.Stepped(decision.Target.EntityId); }
                else pursuit.ExploredStep(main.ObservedSnapshot!.Players.Single());
                await UseNativeHealingPotionIfNeeded(main);
            }
            throw new NativeMeleeChaseBudgetException($"Native melee search reached its hard boundary limit {hardBoundaryLimit}; {pursuit.ExplorationProgress}.");
        } catch (InvalidOperationException) when (nativePath) {
            // A vanished target or interrupted budget must also replace an in-flight server path.
            if (main.ObservedSnapshot!.Players.Single() is { Life: > 0, CurrentAction.Kind: PlayerActionKind.Move })
                await CancelNativeCavesRouteAsync(main, null);
            throw;
        }
    }

    private static NativeMeleePursuit.Decision? PlanNativeMeleePursuit(Main main, Snapshot snapshot,
        PlayerSnapshot player, NativeMeleePursuit pursuit)
    {
        var geometry = DepthGeometry(main, player.LevelId);
        var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry,
            visibleActorsOnly: NativeCavesCombatRecovery.SupportsLevel(player.LevelId),
            includeItems: !NativeCavesCombatRecovery.SupportsLevel(player.LevelId));
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        bool Attackable(MonsterSnapshot target) => NativeDistance(player.PositionX, player.PositionY, target.PositionX, target.PositionY) <= 1
            && AuthoritativeTargetSelector.SelectCombatTarget(snapshot, player.EntityId, target.PositionX, target.PositionY) == target.EntityId;
        return pursuit.Choose(snapshot, player, geometry, Open, Attackable);
    }
}
