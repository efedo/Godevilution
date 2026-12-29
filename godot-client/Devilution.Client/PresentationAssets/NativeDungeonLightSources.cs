using Devilution.Protocol;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Vanilla static and dynamic lights from admitted, presentation-only snapshot state. */
public static partial class NativeDungeonLightSources
{
    /** objects.cpp AddObjectLight/ProcessObjects (vanilla ids); unchanged art ids preserve legacy snapshots. */
    public static int ObjectRadius(uint type) => type switch {
        87 => 3,
        0 or 3 or 8 or 9 or 26 or 65 or 91 => 5,
        44 or 45 or 46 or 47 => 8,
        _ => -1,
    };

    public static void CollectKnown(Snapshot snapshot, uint level, double tick, List<NativeLightSource> sources,
        ClientPresentationPosition? localVisual = null, IReadOnlySet<int>? solidCells = null, int width = 0)
        => CollectKnown(snapshot, level, tick, sources, localVisual, solidCells, width, null);

    /** Optional identities follow only emitted sources; shader/native-kernel inputs remain unchanged. */
    public static void CollectKnown(Snapshot snapshot, uint level, double tick, List<NativeLightSource> sources,
        ClientPresentationPosition? localVisual, IReadOnlySet<int>? solidCells, int width, List<ulong>? identities,
        NativePortalPresentation? portalPresentation = null)
    {
        sources.Clear(); identities?.Clear();
        // A set level keeps its own ID here, outside the art families. Without its sources the whole floor is black.
        if (!NativeDungeonArtScope.Contains(level) && !NativeSetLevelPresentation.IsSetLevel(level)) return;
        // players.cpp InitPlayer: only MyPlayer gets a light id; remote vision is a separate native flag.
        if (snapshot.Players.Count > 0 && snapshot.Players[0].LevelId == level) {
            var player = snapshot.Players[0];
            var position = localVisual ?? AuthoritativePlayerPositionProjection.ResolvePresentation(player, tick);
            AddAt(sources, NativeLightSourceKind.Player, position.X, position.Y, player.LightRadius is >= 2 and <= 15 ? player.LightRadius : 10, solidCells, width, identities, player.EntityId);
        }
        for (var i = 0; i < snapshot.Objects.Count; i++) {
            var value = snapshot.Objects[i];
            var radius = ObjectRadius(value.NativeObjectId);
            if (value.LevelId == level && !value.Destroyed && radius >= 0)
                Add(sources, new(NativeLightSourceKind.Object, value.PositionX, value.PositionY, radius), identities, value.EntityId);
        }
        for (var i = 0; i < snapshot.Monsters.Count; i++) {
            var value = snapshot.Monsters[i];
            // monsters.cpp PlaceUniqueMonst and missiles.cpp AddBerserk (Hellfire Hork Demon excluded from this batch).
            if (value.LevelId != level || !value.Alive || !(value.IsUnique || value.IsBerserked)) continue;
            var position = AuthoritativeMonsterPositionProjection.ResolvePresentation(value, tick);
            AddAt(sources, NativeLightSourceKind.Monster, position.X, position.Y, 3, solidCells, width, identities, value.EntityId);
        }
        // monsters.cpp DiabloDeath adds the reveal light until the ending takes over.
        if (NativeDiabloPresentation.DyingBoss(snapshot, level) is { } diablo)
            Add(sources, new(NativeLightSourceKind.Monster, diablo.PositionX, diablo.PositionY, NativeDiabloPresentation.DeathRadius),
                identities, diablo.EntityId);
        // missiles.cpp AddLight/ChangeLight: the server supplies the current native radius,
        // including impacts. Older hosts and non-emitting missiles leave it absent/zero.
        for (var i = 0; i < snapshot.Projectiles.Count; i++) {
            var value = snapshot.Projectiles[i];
            if (value.LevelId != level || value.NativeAnimation is not { LightRadius: > 0 and <= 15 } light) continue;
            // The wire displacement includes any difference between the native light tile and the published sprite tile.
            // Recover the nearest tile with UpdateMissilePos's [-4,4] residual (ties keep this tile); never extrapolate a light.
            var dx = (light.LightOffsetX + Math.Sign(light.LightOffsetX) * 3) / 8;
            var dy = (light.LightOffsetY + Math.Sign(light.LightOffsetY) * 3) / 8;
            var x = value.PositionX + dx; var y = value.PositionY + dy;
            if (solidCells?.Contains(y * width + x) == true) continue;
            Add(sources, new(NativeLightSourceKind.Missile, x, y, (int)light.LightRadius,
                light.LightOffsetX - dx * 8, light.LightOffsetY - dy * 8), identities, value.EntityId);
        }
        for (var i = 0; i < snapshot.Portals.Count; i++) {
            var value = snapshot.Portals[i];
            var radius = TownPortalRadius(value, snapshot.Tick, tick);
            if (radius > 0 && AuthoritativePortalPresentation.Resolve(value, level) is { } endpoint)
                AddAt(sources, NativeLightSourceKind.Portal, endpoint.X, endpoint.Y, radius, solidCells, width, identities, value.PortalId);
        }
        if (portalPresentation is not null) {
            for (var i = 0; i < snapshot.LevelGeometry.Count; i++) {
                var geometry = snapshot.LevelGeometry[i];
                if (geometry.LevelId != level) continue;
                for (var j = 0; j < geometry.WarpTriggers.Count; j++) {
                    var warp = geometry.WarpTriggers[j];
                    if (NativePortalPresentation.IsBetrayerPortal(warp))
                        AddAt(sources, NativeLightSourceKind.Portal, warp.TriggerX, warp.TriggerY,
                            portalPresentation.BetrayerRadius(warp.WarpId, snapshot.Tick, tick), solidCells, width, identities, warp.WarpId);
                }
                break;
            }
        }
        // monsters.cpp DeleteMonster removes berserk lights, but ordinary unique deaths retain their light.
        for (var i = 0; i < snapshot.Corpses.Count; i++) {
            var value = snapshot.Corpses[i];
            if (value.LevelId == level && value.HasNativeUniqueType
                && !(solidCells?.Contains(value.PositionY * width + value.PositionX) ?? false))
                Add(sources, new(NativeLightSourceKind.Monster, value.PositionX, value.PositionY, 3), identities, value.EntityId);
        }
    }

    /** ProcessTownPortal: duration starts at 100, grows through expLight[0..14], then keeps radius 15 in Idle. */
    public static int TownPortalRadius(PortalSnapshot portal, ulong snapshotTick, double presentationTick)
    {
        if (portal.OwnerEntityId == 0 || !portal.Bidirectional || portal.RemainingTicks == 0) return 0;
        var elapsed = double.IsFinite(presentationTick) ? Math.Clamp(Math.Floor(presentationTick - snapshotTick), 0, portal.RemainingTicks - 1d) : 0;
        return (int)Math.Clamp(100d - portal.RemainingTicks + elapsed, 0, 15);
    }

    /** Blend only matched light identities moving at most one Chebyshev tile, including their native offsets. */
    public static bool CanBlendMovement(ReadOnlySpan<NativeLightSource> previous, ReadOnlySpan<ulong> previousIds,
        ReadOnlySpan<NativeLightSource> current, ReadOnlySpan<ulong> currentIds)
    {
        if (previous.Length != current.Length || previousIds.Length != previous.Length || currentIds.Length != current.Length) return false;
        for (var i = 0; i < current.Length; i++) {
            if (previousIds[i] != currentIds[i] || previous[i].Kind != current[i].Kind) return false;
            var dx = ((long)current[i].X - previous[i].X) * 8 + current[i].OffsetX - previous[i].OffsetX;
            var dy = ((long)current[i].Y - previous[i].Y) * 8 + current[i].OffsetY - previous[i].OffsetY;
            if (Math.Abs(dx) > 8 || Math.Abs(dy) > 8) return false;
            // Object/portal emitters have no walk or flight: relocation is always a snap.
            if ((dx != 0 || dy != 0) && current[i].Kind is NativeLightSourceKind.Object or NativeLightSourceKind.Portal) return false;
        }
        return true;
    }

    private static void Add(List<NativeLightSource> sources, NativeLightSource source, List<ulong>? identities, uint entity)
    {
        sources.Add(source);
        identities?.Add(((ulong)source.Kind << 32) | entity);
    }

    private static void AddAt(List<NativeLightSource> sources, NativeLightSourceKind kind, double x, double y, int radius,
        IReadOnlySet<int>? solidCells, int width, List<ulong>? identities, uint entity)
    {
        var tileX = (int)Math.Floor(x); var tileY = (int)Math.Floor(y);
        // LightManager::ProcessLightList skips dynamic lights on Solid tiles. Static object pre-light bypasses it.
        if (solidCells?.Contains(tileY * width + tileX) == true) return;
        Add(sources, new(kind, tileX, tileY, radius, Math.Clamp((int)((x - tileX) * 8), 0, 7), Math.Clamp((int)((y - tileY) * 8), 0, 7)), identities, entity);
    }
}
