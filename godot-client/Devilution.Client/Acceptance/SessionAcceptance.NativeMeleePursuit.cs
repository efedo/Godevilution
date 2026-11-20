using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task<MonsterSnapshot> FindNativeMeleeTargetAsync(Main main, uint levelId, int maximumMoves,
        uint? preferredTarget, NativeMeleePursuit? pursuit)
    {
        pursuit ??= new NativeMeleePursuit(main.ObservedIdentity?.TickRateHz ?? 20, preferredTarget,
            exploreShallow: nativeWarriorTiming is not null);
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
            var hardBoundaryLimit = pursuit.CanExplore(levelId, preferredTarget) ? maximumMoves + 2 * NativeMeleePursuit.MaximumExplorationSteps : maximumMoves;
            for (var boundaryPass = 0; boundaryPass < hardBoundaryLimit; boundaryPass++) {
                CheckHealingBudget();
                await CheckNativeJourneySafetyAsync(main);
                CheckHealingBudget();
                await PrepareNativeDepthWorldInputAsync(main);
                var snapshot = main.ObservedSnapshot!;
                var player = snapshot.Players.Single();
                Require(player.Life > 0 && player.LevelId == levelId, $"Native melee pursuit left its living L{levelId} context.");
                var geometry = DepthGeometry(main, levelId);
                bool Clickable((int X, int Y) cell) => main.IsWorldPointer(main.ObservedTileScreenPosition(cell.X, cell.Y));
                var acidExit = pursuit.TryLeaveShallowAcid(snapshot, player, geometry, Clickable);
                var decision = acidExit is null ? PlanNativeMeleePursuit(main, snapshot, player, pursuit) : null;
                var exploration = acidExit;
                if (decision is null && exploration is null) {
                    exploration = pursuit.ExploreAfterSearch(snapshot, player, geometry, Clickable, requiredTarget: preferredTarget);
                    if (exploration is null)
                        throw new InvalidOperationException($"Native L{levelId} directed exploration exhausted reachable frontiers or visible waypoints "
                            + $"at ({player.PositionX},{player.PositionY}); {pursuit.ExplorationProgress}.");
                }
                if (decision is { Attack: true }) {
                    if (nativePath && !await NativeMeleePursuit.PrepareAttackAsync(player, main.ObservedPendingCommandCount,
                        () => CancelNativeCavesRouteAsync(main, null),
                        async () => { await WaitForNativeDeepCombatAsync(main, "Native melee attack preparation"); })) continue;
                    return decision.Target;
                }
                if (decision is not null && chaseMoves >= maximumMoves)
                    throw new NativeMeleeChaseBudgetException($"Native melee pursuit exceeded {maximumMoves} chase commands.");
                await WithdrawIfUnsafe(snapshot, attackAvailable: false);
                var explorationOrigin = exploration is null ? ((int X, int Y)?)null : (player.PositionX, player.PositionY);
                bool AttackOrWalkBoundary(Snapshot current)
                {
                    var now = current.Players.Single();
                    Require(now.Life > 0 && now.LevelId == levelId, "Native melee pursuit lost its living floor context.");
                    if (exploration is not null) pursuit.ObserveMap(current, now, DepthGeometryFromSnapshot(current, now.LevelId));
                    var attackAvailable = current.Monsters.Any(target => target.Alive && !target.IsPlayerMinion && target.LevelId == levelId
                        && pursuit.AcceptsAttackBoundary(target.EntityId)
                        && NativeMeleePursuit.IsAttackInRange(now, target)
                        && AuthoritativeTargetSelector.SelectCombatTarget(current, now.EntityId, target.PositionX, target.PositionY) == target.EntityId);
                    return NativeMeleePursuit.WalkBoundary(now, main.ObservedPendingCommandCount, attackAvailable,
                        Withdraw(current, attackAvailable), explorationOrigin);
                }
                if (player.CurrentAction is { Kind: PlayerActionKind.Move }) {
                    await WaitForNativeDeepCombatAsync(main, "Native melee pursuit walk or attack boundary", reached: AttackOrWalkBoundary, afterHealing: CheckHealingBudget);
                    if (nativePath) {
                        var boundary = main.ObservedSnapshot!;
                        await WithdrawIfUnsafe(boundary, attackAvailable: PlanNativeMeleePursuit(main,
                            boundary, boundary.Players.Single(), pursuit) is { Attack: true });
                    }
                    await Frame();
                    continue;
                }
                var step = exploration ?? decision!.ClickPoint(cell => main.IsWorldPointer(main.ObservedTileScreenPosition(cell.X, cell.Y)));
                if (acidExit is not null)
                    Godot.GD.Print($"Native L{levelId} melee search: leaving acid at ({player.PositionX},{player.PositionY}) for ({step.X},{step.Y}).");
                else if (exploration is not null)
                    Godot.GD.Print($"Native L{levelId} melee search: exploring from ({player.PositionX},{player.PositionY}) to ({step.X},{step.Y}); {pursuit.ExplorationProgress}.");
                var sequence = main.ObservedLastQueuedSequence;
                await ClickNativePlayfieldAsync(main, step.X, step.Y, walk: true);
                var receipt = await WaitForNativeDeepCombatAsync(main, "Native melee pursuit step", sequence + 1, AttackOrWalkBoundary, afterHealing: CheckHealingBudget);
                Require(receipt is not null && Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt),
                    $"Native melee pursuit: {receipt?.Status}/{receipt?.RejectReason}.");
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

    private NativeMeleePursuit.Decision? PlanNativeMeleePursuit(Main main, Snapshot snapshot,
        PlayerSnapshot player, NativeMeleePursuit pursuit)
    {
        var geometry = DepthGeometry(main, player.LevelId);
        var deep = NativeCavesCombatRecovery.SupportsLevel(player.LevelId);
        var shallowJourney = !deep && nativeWarriorTiming is not null;
        var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry,
            visibleActorsOnly: deep, includeItems: !deep, avoidAcid: shallowJourney);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        bool Attackable(MonsterSnapshot target) => NativeMeleePursuit.IsAttackInRange(player, target)
            && AuthoritativeTargetSelector.SelectCombatTarget(snapshot, player.EntityId, target.PositionX, target.PositionY) == target.EntityId;
        return pursuit.Choose(snapshot, player, geometry, Open, Attackable, avoidPacks: shallowJourney);
    }
}
