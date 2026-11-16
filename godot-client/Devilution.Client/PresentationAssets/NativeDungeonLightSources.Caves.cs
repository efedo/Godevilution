namespace Devilution.Client.PresentationAssets;

public static partial class NativeDungeonLightSources
{
    /** legacy-native/game/levels/level_l3.cpp PlaceCaveLights: the native d-piece ids, not mega-tiles. */
    public static int CaveLavaRadius(uint piece) => piece is >= 55 and <= 146 or >= 153 and <= 160 or 149 or 151 ? 7 : 0;

    public static void CollectCaveLava(IReadOnlyList<uint> pieces, int width, int height, List<NativeLightSource> sources)
    {
        sources.Clear();
        if (width <= 0 || height <= 0 || pieces.Count != (long)width * height) return;
        for (var cell = 0; cell < pieces.Count; cell++)
            if (CaveLavaRadius(pieces[cell]) is > 0 and var radius)
                sources.Add(new(NativeLightSourceKind.Terrain, cell % width, cell / width, radius));
    }
}
