using Devilution.Protocol;
using Devilution.Client.PresentationAssets;
using System.Runtime.InteropServices;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private IReadOnlyList<uint>? caveLightingPieces;
    private byte[] cavePreLight = [];
    private readonly List<NativeLightSource> caveTerrainLights = [];

    /**
     * Native PlaceCaveLights becomes preLight once; actors and missiles subsequently min-blend over it.
     * Takes the art depth, because LoadL3Dungeon also places these lights in the Poisoned Water Supply.
     */
    private bool RefreshCavePreLight(uint artDepth)
    {
        if (!NativeDungeonFamilies.Caves.Contains(artDepth)) {
            var changed = cavePreLight.Length != 0;
            cavePreLight = []; caveLightingPieces = null;
            return changed;
        }
        var pieces = currentLevel.NativePieceLayer;
        var count = currentLevel.Width * currentLevel.Height;
        if (ReferenceEquals(caveLightingPieces, pieces) && cavePreLight.Length == count) return false;
        caveLightingPieces = pieces;
        if (cavePreLight.Length != count) cavePreLight = new byte[count];
        NativeDungeonLightSources.CollectCaveLava(pieces, currentLevel.Width, currentLevel.Height, caveTerrainLights);
        dungeonLight!.Update(CollectionsMarshal.AsSpan(caveTerrainLights));
        dungeonLight.Levels.CopyTo(cavePreLight);
        return true;
    }
}
