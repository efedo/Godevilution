namespace Devilution.Diablo;

/** Native L4 Pass3, SOL (including lava), transparency and InitL4Triggers. No archive access. */
public sealed record AuthoritativeHellGeometry(
    AuthoritativeHellGenerationResult GenerationResult,
    AuthoritativeLevel Level,
    IReadOnlyList<AuthoritativeCatacombsTrigger> Triggers);

public static class AuthoritativeHellGeometryMaterializer
{
    // objects.cpp ObjChangeMap copies from the replacement layer with inclusive end coordinates.
    internal static AuthoritativeLevel OpenArmory(AuthoritativeHellPopulationResult fresh)
    {
        var closed = fresh.Geometry.GenerationResult;
        var area = closed.SetPiece;
        var opened = closed.MegaTiles.ToArray();
        for (var y = area.Y; y <= area.Y + area.Height; y++)
            for (var x = area.X; x <= area.X + area.Width; x++)
                opened[y * 40 + x] = closed.ReplacementMegaTiles[y * 40 + x];
        var geometry = Materialize(fresh.Geometry.Level.LevelId, closed with { MegaTiles = opened },
            fresh.Metadata, fresh.Geometry.Level.StableSymbol).Level;
        return AuthoritativeCathedralDoors.CopyLevel(geometry, special: [], automapTiles: opened);
    }

    public static AuthoritativeHellGeometry Materialize(uint levelId, AuthoritativeHellGenerationResult generation,
        AuthoritativeHellPopulationMetadata metadata, string stableSymbol,
        AuthoritativeHellGenerationPolicy policy = AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs)
    {
        ArgumentNullException.ThrowIfNull(generation);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentException.ThrowIfNullOrWhiteSpace(stableSymbol);
        if (levelId == 0) throw new ArgumentOutOfRangeException(nameof(levelId));
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        var pieces = AuthoritativeHellPieceMaterializer.Materialize(generation, metadata.Geometry.Pieces);
        var sol = metadata.EffectivePieceProperties;
        var blocked = new List<int>(); var missile = new List<int>(); var vision = new List<int>();
        var triggers = new List<AuthoritativeCatacombsTrigger>();
        for (var cell = 0; cell < pieces.Count; cell++) {
            var flags = (AuthoritativeDunTileFlags)(sol[pieces[cell]] & 0xBF);
            if ((flags & AuthoritativeDunTileFlags.Solid) != 0) blocked.Add(cell);
            if ((flags & AuthoritativeDunTileFlags.BlockMissile) != 0) missile.Add(cell);
            if ((flags & AuthoritativeDunTileFlags.BlockLight) != 0) vision.Add(cell);
            var kind = pieces[cell] switch {
                82 => AuthoritativeCatacombsTriggerKind.PreviousLevel,
                119 => AuthoritativeCatacombsTriggerKind.NextLevel,
                369 when generation.Depth == 15 && policy == AuthoritativeHellGenerationPolicy.QuestDisabledOpenHellStairs
                    => AuthoritativeCatacombsTriggerKind.NextLevel,
                421 when generation.Depth == 13 => AuthoritativeCatacombsTriggerKind.TownWarpUp,
                _ => (AuthoritativeCatacombsTriggerKind?)null,
            };
            if (kind.HasValue) triggers.Add(new(cell % 112, cell / 112, kind.Value, 0));
        }
        var level = new AuthoritativeLevel(levelId, 112, 112, blocked, missile,
            nativeTransparency: generation.NativeTransparency.Select(v => (ushort)v),
            nativePieceLayer: pieces, nativePieceProperties: Enumerable.Range(0, sol.Count)
                .ToDictionary(i => (ushort)i, i => (AuthoritativeDunTileFlags)(sol[i] & 0xBF)),
            nativePieceCollisionCells: blocked, nativePieceMissileBlockedCells: missile,
            nativeVisionBlockedCells: vision, nativeSpecialLayer: new ushort[112 * 112],
            startPositionX: generation.EntryPosition.X, startPositionY: generation.EntryPosition.Y) { StableSymbol = stableSymbol };
        return new(generation, level, triggers.AsReadOnly());
    }
}
