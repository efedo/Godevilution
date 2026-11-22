using System.Security.Cryptography;
using Devilution.Data;

namespace Devilution.Diablo;

/** LoadSetMap and Init*Triggers descriptors. The shared floor owns the mutable geometry. */
internal sealed record NativeSetLevelRule(int Id, uint QuestId, uint ParentDepth, uint RenderDepth,
    string Map, string? Replacement, string? Transparency, int Floor, int Dirt,
    AuthoritativeCathedralPoint Entry, AuthoritativeCathedralPoint Exit, AuthoritativeCathedralPoint ReturnOffset)
{
    internal const uint LeoricQuest = 3013;
    internal uint LevelId => AuthoritativeSetLevelMapCatalog.GetRuntimeLevelId(Id, activeMap: true);
    internal uint EnterWarpId => 0x4000_0100 + 2U * (uint)Id;
    internal uint ReturnWarpId => EnterWarpId + 1;
    internal string Symbol => "campaign-set-" + Id;

    internal static IReadOnlyList<NativeSetLevelRule> Rules { get; } = [
        new(1, LeoricQuest, 3, 1, "sklkng2.dun", "sklkng1.dun", "sklkngt.dun", 13, 22,
            new(83, 44), new(82, 42), new(1, 0)),
        new(2, 3015, 6, 5, "bonecha1.dun", "bonecha2.dun", "bonechat.dun", 3, 12,
            new(70, 40), new(70, 39), new(1, 0)),
        new(4, AuthoritativeNativeCampaign.PoisonedWater, 2, 9, "foulwatr.dun", null, null, 7, 8,
            new(31, 83), new(30, 83), new(0, 1)),
    ];

    // setmaps.cpp LoadSetMap / quests.cpp GetMapReturnPosition / InitVPTriggers.
    internal static NativeSetLevelRule Betrayer { get; } = new(5, AuthoritativeBetrayer.QuestId, 15, 1,
        "vile2.dun", "vile1.dun", "vile1.dun", 13, 22, new(35, 36), new(35, 32), new(1, 1));

    internal static IEnumerable<NativeSetLevelRule> All => Rules.Append(Betrayer);

    internal static bool MatchesBacking(AuthoritativeLevel level)
        => All.Any(rule => rule.LevelId == level.LevelId && rule.Symbol == level.StableSymbol);

    private string AssetFamily => $"l{(RenderDepth - 1) / 4 + 1}";
    internal string AssetPath(string name) => $"levels/{AssetFamily}data/{name}";
    internal string Tiles => AssetPath(AssetFamily + ".til");
    internal string TileFlags => AssetPath(AssetFamily + ".sol");

    internal IEnumerable<string> Inputs()
    {
        yield return AssetPath(Map);
        if (Replacement is not null) yield return AssetPath(Replacement);
        if (Transparency is not null) yield return AssetPath(Transparency);
        yield return Tiles;
        yield return TileFlags;
    }
}

public sealed class AuthoritativeSetLevelAssets
{
    public const string DirectoryName = "native_quest_set_levels";
    public static IReadOnlyList<string> Paths { get; } =
        Array.AsReadOnly(NativeSetLevelRule.Rules.SelectMany(rule => rule.Inputs()).Distinct().ToArray());

    public static IReadOnlyList<string> BetrayerPaths { get; } =
        Array.AsReadOnly(NativeSetLevelRule.Betrayer.Inputs().Distinct().Except(Paths).ToArray());

    private readonly IReadOnlyDictionary<string, byte[]> assets;
    public string Fingerprint { get; }

    public NativeBetrayerTiming? BetrayerTiming { get; }

    private AuthoritativeSetLevelAssets(IReadOnlyDictionary<string, byte[]> assets, string fingerprint, NativeBetrayerTiming? betrayerTiming)
    {
        this.assets = assets;
        Fingerprint = fingerprint;
        BetrayerTiming = betrayerTiming;
    }

    public static AuthoritativeSetLevelAssets LoadDirectory(string directory, bool includeBetrayer = true)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Set-level assets cannot use a reparse point.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var assets = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var timingPath = Path.Combine(directory, NativeBetrayerTiming.FileName);
        var hasBetrayer = includeBetrayer && (File.Exists(timingPath)
            || BetrayerPaths.Any(input => File.Exists(Path.Combine(directory, Path.GetFileName(input)))));
        foreach (var input in hasBetrayer ? Paths.Concat(BetrayerPaths) : Paths) {
            var info = new FileInfo(Path.Combine(directory, Path.GetFileName(input)));
            if (!info.Exists || info.Length is < 4 or > 65_536 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Missing or invalid set-level input {input}.");
            var bytes = File.ReadAllBytes(info.FullName);
            hash.AppendData(SHA256.HashData(bytes));
            assets.Add(input, bytes);
        }
        NativeBetrayerTiming? betrayer = null;
        if (hasBetrayer) {
            var info = new FileInfo(timingPath);
            if (!info.Exists || info.Length is < 1 or > 1024 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The Betrayer set map requires its private cinematic timing.");
            var timing = File.ReadAllText(timingPath);
            betrayer = NativeBetrayerTiming.Read(TsvTable.Parse(NativeBetrayerTiming.FileName, timing));
            hash.AppendData(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(timing)));
        }
        var result = new AuthoritativeSetLevelAssets(assets, Convert.ToHexString(hash.GetHashAndReset()), betrayer);
        foreach (var rule in hasBetrayer ? NativeSetLevelRule.All : NativeSetLevelRule.Rules)
            _ = result.Load(rule, 0);
        return result;
    }

    internal static AuthoritativeSetLevelAssets? LoadProfile(ContentManifest manifest, bool includeBetrayer)
    {
        var content = manifest.Packs.SingleOrDefault(pack => pack.Id == AuthoritativeCatacombsPopulationMetadata.ProfileSidecarPackId);
        if (content?.SourceDirectory is not { } source)
            return null;
        var directory = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(source))!, DirectoryName);
        return Directory.Exists(directory) ? LoadDirectory(directory, includeBetrayer) : null;
    }

    private AuthoritativeDunMapAsset Map(NativeSetLevelRule rule, string name)
        => AuthoritativeDunMapAsset.Load(name, assets[rule.AssetPath(name)]);

    public IReadOnlyList<(int NativeType, int Depth)> MonsterArt()
        => (BetrayerTiming is null ? NativeSetLevelRule.Rules : NativeSetLevelRule.All).SelectMany(rule => NativeSetLevelDungeon.Placements(Map(rule, rule.Map), monster: true)
            .Select(row => (row.Type, (int)rule.RenderDepth))).Append((50, 1)).Distinct().ToArray();

    internal NativeSetLevelDungeon Load(NativeSetLevelRule rule, uint seed)
    {
        var active = Map(rule, rule.Map);
        var replacement = rule.Replacement is null ? null : Map(rule, rule.Replacement);
        var transparency = rule.Transparency is null ? active : Map(rule, rule.Transparency);
        if (replacement is not null && (replacement.MegaWidth != active.MegaWidth || replacement.MegaHeight != active.MegaHeight)
            || transparency.MegaWidth != active.MegaWidth || transparency.MegaHeight != active.MegaHeight)
            throw new InvalidDataException($"Set-level input dimensions disagree for {rule.Map}.");
        var flags = new byte[AuthoritativeDunTilePropertyCatalog.NativeTileCount];
        var sol = assets[rule.TileFlags];
        if (sol.Length > flags.Length)
            throw new InvalidDataException($"Native SOL input {rule.TileFlags} exceeds the native piece table.");
        for (var i = 0; i < sol.Length; i++)
            flags[i] = (byte)(sol[i] & 0xBF);
        return new(rule, active, replacement, transparency,
            AuthoritativeDunPieceCatalog.LoadTil(rule.Tiles, assets[rule.Tiles]),
            AuthoritativeDunTilePropertyCatalog.LoadSol(rule.TileFlags, flags), seed);
    }
}

internal sealed class NativeSetLevelDungeon
{
    private const int Width = AuthoritativeLevel.NativeMaximumWidth;
    private const int MegaWidth = AuthoritativeLevel.NativeMaximumMegaWidth;
    private readonly ushort[] active, replacement, transparency;
    private readonly int[] variableFloor;
    private readonly AuthoritativeDunPieceDefinition[] pieces;
    private readonly IReadOnlyDictionary<ushort, AuthoritativeDunTileFlags> properties;
    internal NativeSetLevelRule Rule { get; }
    internal AuthoritativeLevel Geometry { get; private set; }
    internal uint Seed { get; }
    internal uint PopulationSeed { get; }
    internal (int Type, AuthoritativeCathedralPopulationPoint Tile)[] Monsters { get; }
    internal (int Type, AuthoritativeCathedralPopulationPoint Tile)[] Objects { get; }

    internal NativeSetLevelDungeon(NativeSetLevelRule rule, AuthoritativeDunMapAsset map, AuthoritativeDunMapAsset? pre,
        AuthoritativeDunMapAsset trans, AuthoritativeDunPieceCatalog til, AuthoritativeDunTilePropertyCatalog sol, uint seed)
    {
        Rule = rule;
        pieces = til.Definitions.ToArray();
        properties = sol.Definitions.ToDictionary(row => (ushort)row.PieceId, row => row.Flags);
        Seed = seed;
        var random = new DiabloRandom(seed);
        // LoadGameLevel initializes the full monster pool before LoadSetMap.
        random.Discard(2 * AuthoritativeCathedralPopulationParameters.MonsterCapacity);
        replacement = pre is null ? [] : ReadTiles(pre, random);
        PopulationSeed = random.State;
        active = ReadTiles(map, null);
        variableFloor = rule.RenderDepth == 1 ? Enumerable.Range(0, map.TileLayer.Count)
            .Where(index => map.TileLayer[index] == 0)
            .Select(index => index / map.MegaWidth * MegaWidth + index % map.MegaWidth).ToArray() : [];
        transparency = new ushort[Width * Width];
        for (var y = 0; y < trans.TileHeight; y++)
            for (var x = 0; x < trans.TileWidth; x++)
                transparency[(y + 16) * Width + x + 16] = (byte)trans.TransparencyLayer[y * trans.TileWidth + x];
        Monsters = Placements(map, monster: true).ToArray();
        Objects = Placements(map, monster: false).ToArray();
        Geometry = Build(active);
        if (!Geometry.IsWalkable(rule.Entry.X, rule.Entry.Y) || !Geometry.IsWalkable(rule.Exit.X, rule.Exit.Y))
            throw new InvalidDataException($"Set-level {rule.Map} has a blocked start or return trigger.");
        if (pre is not null) _ = Build(replacement);
    }

    internal void FillFloor(Devilution.Engine.DeterministicLegacyRandom random)
    {
        if (variableFloor.Length == 0) return;
        foreach (var cell in variableFloor)
            active[cell] = random.RandomIntLessThan(3) switch { 1 => 162, 2 => 163, _ => (ushort)Rule.Floor };
        Geometry = Build(active);
    }

    private ushort[] ReadTiles(AuthoritativeDunMapAsset map, DiabloRandom? random)
    {
        if (map.MegaWidth > MegaWidth || map.MegaHeight > MegaWidth)
            throw new InvalidDataException($"Set-level {map.SourcePath} exceeds the native grid.");
        var tiles = Enumerable.Repeat((ushort)Rule.Dirt, MegaWidth * MegaWidth).ToArray();
        for (var y = 0; y < map.MegaHeight; y++)
            for (var x = 0; x < map.MegaWidth; x++) {
                var value = map.TileLayer[y * map.MegaWidth + x];
                if (value == 0) {
                    value = (ushort)Rule.Floor;
                    if (Rule.RenderDepth == 1 && random is not null)
                        value = random.RandomIntLessThan(3) switch { 1 => 162, 2 => 163, _ => value };
                }
                tiles[y * MegaWidth + x] = value;
            }
        return tiles;
    }

    // SetMapMonsters and SetMapObjects read the low byte in row-major order.
    internal static IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> Placements(
        AuthoritativeDunMapAsset map, bool monster)
    {
        var layer = monster ? map.MonsterLayer : map.ObjectLayer;
        var conversion = monster ? AuthoritativeHellPopulationLayout.MonstConvTbl : AuthoritativeHellPopulationLayout.ObjTypeConv;
        for (var cell = 0; cell < layer.Count; cell++) {
            var id = (byte)layer[cell];
            if (id == 0) continue;
            var index = monster ? id - 1 : id;
            if (index >= conversion.Length || conversion[index] < 0)
                throw new InvalidDataException($"Invalid set-level DUN {(monster ? "monster" : "object")} {id} in {map.SourcePath}.");
            yield return (conversion[index], new(16 + cell % map.TileWidth, 16 + cell / map.TileWidth));
        }
    }

    // AddSKingObjs/AddSChamObjs and ObjChangeMap use inclusive linked regions.
    internal IEnumerable<(int X, int Y, int Width, int Height, AuthoritativeCathedralPoint[] Triggers)> Links()
    {
        if (Rule.Id == 1) {
            yield return (20, 7, 3, 3, [new(64, 34)]);
            yield return (20, 14, 1, 2, [new(64, 59)]);
            yield return (8, 1, 7, 10, [new(27, 37), new(46, 35), new(49, 53), new(27, 53)]);
        } else if (Rule.Id == 2) {
            yield return (17, 0, 4, 5, [new(37, 30)]);
            yield return (13, 0, 3, 5, [new(37, 46)]);
        }
    }

    internal AuthoritativeLevel Project(IReadOnlyCollection<(int X, int Y)> operated, int betrayerStage = 0,
        bool betrayerResynced = false)
    {
        if (operated.Count == 0 && betrayerStage < 4 || replacement.Length == 0) return Geometry;
        var tiles = (ushort[])active.Clone();
        foreach (var (x, y, w, h, triggers) in Links()) {
            if (!triggers.All(point => operated.Contains((point.X, point.Y)))) continue;
            for (var row = y; row <= y + h; row++)
                Array.Copy(replacement, row * MegaWidth + x, tiles, row * MegaWidth + x, w + 1);
        }
        // objects.cpp OperateBook/UpdateCircle and monsters.cpp LazarusAi.
        if (Rule.Id == 5) {
            if (operated.Contains((26, 45))) CopyRegion(1, 1, 9, 10);
            if (operated.Contains((45, 46))) CopyRegion(11, 1, 20, 10);
            if (betrayerStage >= 4) {
                // ResyncQuests uses a wider rectangle than the live UpdateCircle operation.
                if (betrayerResynced) CopyRegion(1, 11, 20, 18);
                else CopyRegion(7, 11, 13, 18);
            }
            if (betrayerStage >= 6) CopyRegion(1, 18, 20, 24);
        }
        return Build(tiles);

        void CopyRegion(int x, int y, int endX, int endY)
        {
            for (var row = y; row <= endY; row++)
                Array.Copy(replacement, row * MegaWidth + x, tiles, row * MegaWidth + x, endX - x + 1);
        }
    }

    private AuthoritativeLevel Build(ushort[] tiles)
    {
        var fine = new ushort[Width * Width];
        for (var y = 0; y < Width; y += 2)
            for (var x = 0; x < Width; x += 2) {
                var id = x is >= 16 and < 96 && y is >= 16 and < 96
                    ? tiles[(y - 16) / 2 * MegaWidth + (x - 16) / 2] : Rule.Dirt;
                if (id < 1 || id > pieces.Length)
                    throw new InvalidDataException($"Set-level {Rule.Map} references invalid megatile {id}.");
                var piece = pieces[id - 1];
                var cell = y * Width + x;
                fine[cell] = (ushort)piece.NorthWestPieceId;
                fine[cell + 1] = (ushort)piece.NorthEastPieceId;
                fine[cell + Width] = (ushort)piece.SouthWestPieceId;
                fine[cell + Width + 1] = (ushort)piece.SouthEastPieceId;
            }
        var blocked = Cells(AuthoritativeDunTileFlags.Solid);
        var missile = Cells(AuthoritativeDunTileFlags.BlockMissile);
        var special = Rule.RenderDepth == 1 ? fine.Select(AuthoritativeCathedralDoors.InitialSpecial).ToArray()
            : Rule.RenderDepth == 5 ? CatacombsSpecial(fine) : new ushort[fine.Length];
        return new AuthoritativeLevel(Rule.LevelId, Width, Width, blocked, missile,
            nativeTransparency: transparency, nativePieceLayer: fine, nativePieceProperties: properties,
            nativePieceCollisionCells: blocked, nativePieceMissileBlockedCells: missile,
            startPositionX: Rule.Entry.X, startPositionY: Rule.Entry.Y,
            nativeVisionBlockedCells: Cells(AuthoritativeDunTileFlags.BlockLight), nativeSpecialLayer: special) {
                StableSymbol = Rule.Symbol, NativeAutomapTiles = Array.AsReadOnly(tiles),
            };

        int[] Cells(AuthoritativeDunTileFlags flag) => Enumerable.Range(0, fine.Length)
            .Where(index => (properties.GetValueOrDefault(fine[index]) & flag) != 0).ToArray();
    }

    private static ushort[] CatacombsSpecial(ushort[] fine)
    {
        var special = fine.Select(piece => (ushort)(piece switch { 540 or 177 or 550 => 5, 541 or 552 => 6, _ => 0 })).ToArray();
        for (var cell = 0; cell < fine.Length; cell++) {
            if (fine[cell] == 131 && cell < fine.Length - 2 * Width) {
                special[cell + Width] = 2;
                special[cell + 2 * Width] = 1;
            } else if (fine[cell] is 134 or 138 && cell % Width < Width - 2) {
                special[cell + 1] = 3;
                special[cell + 2] = 4;
            }
        }
        return special;
    }
}
