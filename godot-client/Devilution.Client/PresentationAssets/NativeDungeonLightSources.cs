using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Native static lights and the local player's light; missile phase inputs are appended by their presentation projection. */
public static class NativeDungeonLightSources
{
    /** objects.cpp AddObjectLight/ProcessObjects (vanilla ids); unchanged art ids preserve legacy snapshots. */
    public static int ObjectRadius(uint type) => type switch {
        87 => 3,
        0 or 3 or 8 or 9 or 26 or 65 or 91 => 5,
        44 or 45 or 46 or 47 => 8,
        _ => -1,
    };

    public static void CollectKnown(Snapshot snapshot, uint level, double tick, List<NativeLightSource> sources, ClientPresentationPosition? localVisual = null, IReadOnlySet<int>? solidCells = null, int width = 0)
    {
        sources.Clear();
        if (level is 0 or > 8) return;
        // players.cpp InitPlayer: only MyPlayer gets a light id; remote vision is a separate native flag.
        if (snapshot.Players.Count > 0 && snapshot.Players[0].LevelId == level) {
            var player = snapshot.Players[0];
            var position = localVisual ?? AuthoritativePlayerPositionProjection.ResolvePresentation(player, tick);
            AddAt(sources, NativeLightSourceKind.Player, position.X, position.Y, player.LightRadius is >= 2 and <= 15 ? player.LightRadius : 10, solidCells, width);
        }
        for (var i = 0; i < snapshot.Objects.Count; i++) {
            var value = snapshot.Objects[i];
            var radius = ObjectRadius(value.NativeObjectId);
            if (value.LevelId == level && !value.Destroyed && radius >= 0)
                sources.Add(new(NativeLightSourceKind.Object, value.PositionX, value.PositionY, radius));
        }
        for (var i = 0; i < snapshot.Monsters.Count; i++) {
            var value = snapshot.Monsters[i];
            // monsters.cpp PlaceUniqueMonst and missiles.cpp AddBerserk (Hellfire Hork Demon excluded from this batch).
            if (value.LevelId != level || !value.Alive || !(value.IsUnique || value.IsBerserked)) continue;
            var position = AuthoritativeMonsterPositionProjection.ResolvePresentation(value, tick);
            AddAt(sources, NativeLightSourceKind.Monster, position.X, position.Y, 3, solidCells, width);
        }
        for (var i = 0; i < snapshot.Corpses.Count; i++) {
            var value = snapshot.Corpses[i];
            if (value.LevelId == level && value.HasNativeUniqueType && value.Animation is not null
                && !(solidCells?.Contains(value.PositionY * width + value.PositionX) ?? false))
                sources.Add(new(NativeLightSourceKind.Monster, value.PositionX, value.PositionY, 3));
        }
    }

    private static void AddAt(List<NativeLightSource> sources, NativeLightSourceKind kind, double x, double y, int radius, IReadOnlySet<int>? solidCells, int width)
    {
        var tileX = (int)Math.Floor(x); var tileY = (int)Math.Floor(y);
        // LightManager::ProcessLightList skips dynamic lights on Solid tiles. Static object pre-light bypasses it.
        if (solidCells?.Contains(tileY * width + tileX) == true) return;
        sources.Add(new(kind, tileX, tileY, radius, Math.Clamp((int)((x - tileX) * 8), 0, 7), Math.Clamp((int)((y - tileY) * 8), 0, 7)));
    }
}
