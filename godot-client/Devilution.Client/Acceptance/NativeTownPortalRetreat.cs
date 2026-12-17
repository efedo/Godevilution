using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** The native scroll, cast, enter, restock and owner-return route; gameplay remains in the normal controls. */
internal static class NativeTownPortalRetreat
{
    internal const uint SpellId = 39;
    internal static int DesiredScrolls(uint deepestFloor) => deepestFloor switch {
        >= 9 => 5, >= 4 => 2, _ => 0,
    };
    internal const int CastAttempts = 6;
    internal static bool IsScroll(ItemStateSnapshot state) => !state.Deleted && state.SpellId == SpellId
        && state.SpellSourceKind == ItemSpellSourceKind.ConsumableItem;
    internal static int Scrolls(PlayerSnapshot player) => player.Inventory.Count(item => IsScroll(item.State))
        + player.Belt.Count(item => IsScroll(item.State));
    internal static int Offer(IReadOnlyList<StoreItemSnapshot> rows, uint gold, int scrolls = 0, uint refillBudget = 0)
    {
        // Keep one escape available. A spare scroll must leave enough gold for the next shallow healing reserve.
        var spendable = scrolls == 0 ? gold : gold - Math.Min(gold, refillBudget);
        for (var i = 0; i < rows.Count; i++) if (IsScroll(rows[i].State) && rows[i].Price <= spendable) return i;
        return -1;
    }
    internal static PortalSnapshot? OwnedPortal(Snapshot snapshot, uint level)
        => snapshot.Portals.FirstOrDefault(portal => portal.OwnerEntityId == snapshot.Players[0].EntityId
            && portal.Bidirectional && portal.RemainingTicks > 0 && portal.SourceLevelId == level && portal.DestinationLevelId == 0);
    internal static int SourceIndex(Snapshot snapshot)
    {
        var sources = AuthoritativeSpellSourceSelector.GetSources(snapshot);
        for (var i = 0; i < sources.Count; i++)
            if (sources[i].SpellId == SpellId && sources[i].Kind == CastSourceKind.ConsumableItem) return i;
        return -1;
    }

    /** Prefer an empty adjacent cast tile; when boxed in, native AddTownPortal can search around our own tile. */
    internal static (int X, int Y) CastTarget(Snapshot scene)
    {
        var player = scene.Players[0];
        var geometry = scene.LevelGeometry.Single(value => value.LevelId == player.LevelId);
        foreach (var step in new[] { (0, -1), (-1, 0), (1, 0), (0, 1), (-1, -1), (1, -1), (1, 1), (-1, 1) }) {
            var x = player.PositionX + step.Item1; var y = player.PositionY + step.Item2;
            if (x < 0 || y < 0 || x >= geometry.Width || y >= geometry.Height
                || !CanStep(geometry, player.PositionX, player.PositionY, x, y)
                || geometry.BlockedCells.Contains(y * geometry.Width + x) || geometry.MissileBlockedCells.Contains(y * geometry.Width + x)
                || scene.Projectiles.Any(missile => NativeMeleePursuit.IsAcidHazard(missile, player.LevelId)
                    && missile.PositionX == x && missile.PositionY == y)
                || scene.Monsters.Any(monster => monster.Alive && (monster.LevelId == 0 || monster.LevelId == player.LevelId) && AuthoritativeMonsterPositionProjection.IsAt(monster, x, y))
                || scene.Players.Any(other => other.EntityId != player.EntityId && other.Life > 0
                    && (other.LevelId == 0 || other.LevelId == player.LevelId)
                    && (other.PositionX == x && other.PositionY == y || AuthoritativePlayerPositionProjection.Resolve(other) is var reserved && reserved.X == x && reserved.Y == y))
                || scene.Objects.Any(value => (value.LevelId == 0 || value.LevelId == player.LevelId) && value.PositionX == x && value.PositionY == y)) continue;
            return (x, y);
        }
        return (player.PositionX, player.PositionY);
    }

    /** Resolve the ordinary world cast against the snapshot present at actual input dispatch. */
    internal static async Task<(int X, int Y)> PressCastAsync(Func<Snapshot> observe, Func<Task> prepare, Action<int, int> press)
    {
        await prepare();
        var target = CastTarget(observe());
        press(target.X, target.Y); // No await may separate this choice from the real mouse press.
        return target;
    }

    /**
     * Native tile_properties.cpp CanStep (IsTileNotSolid), as the host's player path applies it with the level's
     * blocked cells: a diagonal step needs both cardinal corner tiles open. Static objects and actors do not block a corner.
     */
    internal static bool CanStep(LevelGeometrySnapshot geometry, int fromX, int fromY, int toX, int toY)
    {
        bool Walkable(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height
            && !geometry.BlockedCells.Contains(y * geometry.Width + x);
        return fromX == toX || fromY == toY || Walkable(toX, fromY) && Walkable(fromX, toY);
    }

    internal static bool CanEnterAdjacentPortal(Snapshot scene, PortalSnapshot portal)
    {
        var player = scene.Players.Single();
        return player.LevelId == portal.SourceLevelId
            && Math.Max(Math.Abs(player.PositionX - portal.SourcePositionX), Math.Abs(player.PositionY - portal.SourcePositionY)) <= 1
            && scene.LevelGeometry.FirstOrDefault(value => value.LevelId == player.LevelId) is { } geometry
            && CanStep(geometry, player.PositionX, player.PositionY, portal.SourcePositionX, portal.SourcePositionY)
            && !NativeObjectApproachPath.IsActorOccupied(scene, player.LevelId, portal.SourcePositionX, portal.SourcePositionY);
    }

    /** The adjacent monster standing on the portal is the only one whose death opens it. */
    internal static uint? PortalBlocker(Snapshot scene, PortalSnapshot portal)
    {
        var player = scene.Players.Single();
        if (player.LevelId != portal.SourceLevelId) return null;
        return scene.Monsters.FirstOrDefault(monster => monster.PositionX == portal.SourcePositionX && monster.PositionY == portal.SourcePositionY
            && NativeCavesExitDefense.FocusedTarget(scene, player, monster.EntityId) is not null)?.EntityId;
    }

    /** Drive an entry step through real controls; portal identity comes from the declared destination. */
    internal static async Task RequestEntryAsync(Snapshot scene, PortalSnapshot portal,
        Func<int, int, bool, Task> clickWorld, Func<string, Task> chooseDestination)
    {
        var player = scene.Players.Single();
        var target = AuthoritativeWorldDestinationSelector.GetDestinations(scene)
            .SingleOrDefault(value => value.IsPortal && value.Id == portal.PortalId)
            ?? throw new InvalidOperationException($"The native escape portal {portal.PortalId} has no declared endpoint on L{player.LevelId}.");
        var current = scene.Portals.Single(value => value.PortalId == portal.PortalId);
        if (current.OwnerEntityId != portal.OwnerEntityId || current.SourceLevelId != portal.SourceLevelId
            || current.DestinationLevelId != portal.DestinationLevelId || current.RemainingTicks == 0
            || current.Bidirectional != portal.Bidirectional
            || current.SourcePositionX != portal.SourcePositionX || current.SourcePositionY != portal.SourcePositionY
            || current.DestinationPositionX != portal.DestinationPositionX || current.DestinationPositionY != portal.DestinationPositionY)
            throw new InvalidOperationException($"The exact native escape portal {portal.PortalId} changed before entry.");
        if (player.PositionX == target.X && player.PositionY == target.Y)
            await chooseDestination(target.Key); // A floor item under the portal wins an ordinary world click.
        else
            await clickWorld(target.X, target.Y, true);
    }

    internal static async Task<PortalSnapshot?> EscapeAsync(Func<Snapshot> observe, Func<Task> safety,
        Func<Task> cast, Func<PortalSnapshot, Task> enter)
    {
        var level = observe().Players.Single().LevelId;
        // Lazarus's lair has no exit until he dies; native portal.cpp opens a Town Portal from set levels too.
        if (level == 0 || level > 16 && !NativeHellTravelPolicy.AppliesToCombat(level)) return null;
        (uint? PortalId, int X, int Y, int Scrolls)? castFrom = null;
        for (var attempt = 0; attempt <= CastAttempts; attempt++) {
            var before = observe();
            var beforePlayer = before.Players.Single();
            var standingPortalId = beforePlayer.LevelId == level && OwnedPortal(before, level) is { } standing
                && (standing.SourcePositionX, standing.SourcePositionY) == (beforePlayer.PositionX, beforePlayer.PositionY)
                ? standing.PortalId : (uint?)null;
            await safety();
            var scene = observe();
            var player = scene.Players.Single();
            var portal = OwnedPortal(scene, level);
            var scrolls = Scrolls(player);
            if (player.LevelId != level) {
                // ProcessTownPortal can carry us away during the cast or as a hit recovers.
                if (player.LevelId == 0 && portal is not null && (
                    standingPortalId == portal.PortalId
                    || player.CurrentAction is { Kind: PlayerActionKind.LevelTransition } action && action.TargetEntityId == portal.PortalId
                    || castFrom is { } castAttempt && castAttempt.PortalId != portal.PortalId && scrolls < castAttempt.Scrolls
                        && (portal.SourcePositionX, portal.SourcePositionY) == (castAttempt.X, castAttempt.Y)))
                    return portal.Clone();
                throw new InvalidOperationException("Town Portal escape left its source floor before entering its portal.");
            }
            if (portal is not null && (scrolls == 0
                || Math.Max(Math.Abs((long)portal.SourcePositionX - player.PositionX),
                    Math.Abs((long)portal.SourcePositionY - player.PositionY)) <= 5)) {
                var retained = portal.Clone();
                await enter(retained);
                if (observe().Players.Single().LevelId != 0 || !observe().Portals.Any(value => value.PortalId == retained.PortalId
                    && value.OwnerEntityId == retained.OwnerEntityId && value.SourceLevelId == level
                    && value.DestinationLevelId == 0 && value.Bidirectional && value.RemainingTicks > 0))
                    throw new InvalidOperationException("Town Portal escape did not retain its owned return endpoint in Town.");
                return retained;
            }
            if (attempt == CastAttempts || scrolls == 0) return null;
            castFrom = (portal?.PortalId, player.PositionX, player.PositionY, scrolls);
            await cast(); // A hit-interrupted cast retains the scroll; re-read both source and portal on the next pass.
        }
        return null;
    }

    internal static async Task<bool> RoundTripAsync(Func<Snapshot> observe, Func<Task> safety, Func<Task> cast,
        Func<PortalSnapshot, Task> enter, Func<Task> restock)
    {
        var portal = await EscapeAsync(observe, safety, cast, enter);
        if (portal is null) return false;
        await safety(); await restock();
        await ReturnAsync(portal, observe, safety, enter);
        return true;
    }

    /** Reuse the exact escape endpoint after shopping, including before the first native warp-up trip. */
    internal static async Task ReturnAsync(PortalSnapshot portal, Func<Snapshot> observe, Func<Task> safety,
        Func<PortalSnapshot, Task> enter)
    {
        await safety();
        var before = observe();
        var current = before.Portals.SingleOrDefault(value => value.PortalId == portal.PortalId);
        if (before.Players.Single().LevelId != 0 || current is null
            || current.OwnerEntityId != portal.OwnerEntityId || current.OwnerEntityId != before.Players.Single().EntityId
            || current.SourceLevelId != portal.SourceLevelId || current.DestinationLevelId != 0
            || !current.Bidirectional || current.RemainingTicks == 0
            || current.SourcePositionX != portal.SourcePositionX || current.SourcePositionY != portal.SourcePositionY
            || current.DestinationPositionX != portal.DestinationPositionX || current.DestinationPositionY != portal.DestinationPositionY)
            throw new InvalidOperationException("Town restock lost the exact owned Town Portal return.");
        await enter(current);
        var after = observe();
        if (after.Players.Single().LevelId != portal.SourceLevelId || after.Portals.Any(value => value.PortalId == portal.PortalId))
            throw new InvalidOperationException("Town Portal owner return did not resume its source floor and close the portal.");
        await safety();
    }
}
