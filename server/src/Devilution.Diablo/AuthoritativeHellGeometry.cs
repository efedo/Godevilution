namespace Devilution.Diablo;

/** Native L4 Pass3, SOL (including lava), transparency and InitL4Triggers. No archive access. */
public sealed record AuthoritativeHellGeometry(
    AuthoritativeHellGenerationResult GenerationResult,
    AuthoritativeLevel Level,
    IReadOnlyList<AuthoritativeCatacombsTrigger> Triggers);

public static class AuthoritativeHellGeometryMaterializer
{
    internal static AuthoritativeLevel OpenArmory(AuthoritativeHellPopulationResult fresh)
        => ChangeMap(fresh.Geometry.Level.LevelId, fresh.Geometry.GenerationResult, fresh.Metadata,
            fresh.Geometry.Level.StableSymbol, [fresh.Geometry.GenerationResult.SetPiece]);

    internal static AuthoritativeLevel OpenDiabloQuads(uint levelId, AuthoritativeDiabloQuads quads,
        string symbol, IReadOnlyList<AuthoritativeHellRectangle> ranges)
    {
        var opened = ChangeMap(levelId, quads.Layout, quads.Metadata, symbol, ranges);
        return AuthoritativeCathedralDoors.CopyLevel(opened,
            vision: opened.NativeVisionBlockedCells.Concat(opened.NativePieceCollisionCells).Distinct());
    }

    // objects.cpp ObjChangeMap copies from the replacement layer with inclusive end coordinates.
    private static AuthoritativeLevel ChangeMap(uint levelId, AuthoritativeHellGenerationResult layout,
        AuthoritativeHellPopulationMetadata metadata, string symbol, IReadOnlyList<AuthoritativeHellRectangle> ranges)
    {
        var opened = layout.MegaTiles.ToArray();
        foreach (var area in ranges)
            for (var y = area.Y; y <= area.Y + area.Height; y++)
                for (var x = area.X; x <= area.X + area.Width; x++)
                    opened[y * 40 + x] = layout.ReplacementMegaTiles[y * 40 + x];
        var geometry = Materialize(levelId, layout with { MegaTiles = opened }, metadata, symbol).Level;
        return AuthoritativeCathedralDoors.CopyLevel(geometry, special: [], automapTiles: opened);
    }

    // quests.cpp ResyncQuests copies the L4PENTA2 replacement tiles over the closed pentagram.
    internal static AuthoritativeLevel OpenPentagram(uint levelId, AuthoritativeHellGenerationResult generation,
        AuthoritativeHellPopulationMetadata metadata, string symbol, IReadOnlyList<ushort>? transparency = null)
    {
        var origin = generation.StairsDown!.Value;
        var tiles = generation.MegaTiles.ToArray();
        var replacement = generation.ReplacementMegaTiles.ToArray();
        for (var y = origin.Y; y <= origin.Y + 5; y++)
            Array.Copy(replacement, y * 40 + origin.X, tiles, y * 40 + origin.X, 6);
        var level = Materialize(levelId, generation with { MegaTiles = tiles }, metadata, symbol,
            AuthoritativeHellGenerationPolicy.QuestDisabledOpenHellStairs).Level;
        return AuthoritativeCathedralDoors.CopyLevel(level, special: [], automapTiles: tiles,
            transparency: transparency);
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
