using System.Security.Cryptography;
using Devilution.Data;

namespace Devilution.Diablo;

/** The retail L2 set pieces used by InitSetPiece, DRLG_CheckQuests and the population phases. */
public sealed class AuthoritativeCatacombsQuestAssets
{
    public const string DirectoryName = "native_catacombs_quests";
    public static IReadOnlyList<string> FileNames { get; } = Array.AsReadOnly(new[] {
        "blind1.dun", "blind2.dun", "blood1.dun", "blood2.dun", "bonestr1.dun", "bonestr2.dun",
    });
    public const string ZharSpeechFileName = "zhar2-ticks.txt";
    internal const uint MagicRock = 3001;
    internal const uint Zhar = 3004;
    internal const uint Blind = 3009;
    internal const uint Valor = 3010;
    internal const uint Chamber = 3015;
    internal const int RockStand = 23, ChamberBook = 41, BlindBook = 71, BloodBook = 72, Pedestal = 73;
    public const int ZharUnique = 2;
    internal const int Counselor = 105;
    internal const string ZharIdentity = "native-catacombs-unique-002";
    internal const int NativeRock = 9;
    internal const int NativeStone = 21, NativeOpticUnique = 3, NativeValorUnique = 7, NativeEmpyreanUnique = 2;
    internal const uint RockItem = 2135, BloodStone = 2143;
    internal static AuthoritativeCathedralPopulationPoint WorldPoint(AuthoritativeCatacombsRectangle area, int x, int y)
        => new(16 + 2 * area.X + x, 16 + 2 * area.Y + y);

    private readonly AuthoritativeDunMapAsset[] maps;
    public string Fingerprint { get; }
    private readonly int zharSpeechTicks;

    private AuthoritativeCatacombsQuestAssets(AuthoritativeDunMapAsset[] maps, string fingerprint, int zharSpeechTicks)
    {
        this.maps = maps;
        Fingerprint = fingerprint;
        this.zharSpeechTicks = zharSpeechTicks;
    }

    public static AuthoritativeCatacombsQuestAssets LoadDirectory(string directory)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("The Catacombs quest asset directory cannot be a reparse point.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var maps = new AuthoritativeDunMapAsset[FileNames.Count];
        for (var index = 0; index < maps.Length; index++) {
            var name = FileNames[index];
            var path = Path.Combine(directory, name);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is < 4 or > 65536
                || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Missing or invalid Catacombs quest asset {name}.");

            var data = File.ReadAllBytes(path);
            hash.AppendData(System.Text.Encoding.ASCII.GetBytes(name));
            hash.AppendData(SHA256.HashData(data));
            // bonestr1/2 contain the first three fine layers. Neither native consumer
            // reads a transparency layer. Supply the unused layer for the shared parser.
            if (index >= 4 && data.Length == 2 * (2 + 13 * 7 * 7))
                Array.Resize(ref data, 2 * (2 + 17 * 7 * 7));
            var map = maps[index] = AuthoritativeDunMapAsset.Load(name, data);
            var size = index switch { < 2 => (11, 11), < 4 => (10, 16), _ => (7, 7) };
            if ((map.MegaWidth, map.MegaHeight) != size || map.TileLayer.Any(tile => tile > 160))
                throw new InvalidDataException($"Invalid Catacombs quest map dimensions or tiles in {name}.");
        }
        var speech = new FileInfo(Path.Combine(directory, ZharSpeechFileName));
        if (!speech.Exists || speech.Length is < 1 or > 12 || (speech.Attributes & FileAttributes.ReparsePoint) != 0
            || !int.TryParse(File.ReadAllText(speech.FullName), out var ticks) || ticks is < 1 or > 600)
            throw new InvalidDataException("Missing or invalid Catacombs Zhar speech duration.");
        hash.AppendData(System.Text.Encoding.ASCII.GetBytes(ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return new(maps, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), ticks);
    }

    internal static AuthoritativeCatacombsQuestAssets? LoadProfile(ContentManifest manifest)
    {
        var source = manifest.Packs.SingleOrDefault(pack => pack.Id == AuthoritativeCatacombsPopulationMetadata.ProfileSidecarPackId)
            ?.SourceDirectory;
        if (source is null)
            return null;
        var directory = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(source))!, DirectoryName);
        return Directory.Exists(directory) ? LoadDirectory(directory) : null;
    }

    /** Required art types come from the DUN monster layer, including those outside the ordinary bestiary. */
    public IReadOnlyList<int> MapMonsterTypes(int depth)
    {
        var layout = depth switch {
            5 => new AuthoritativeCatacombsQuestLayout(false, false, Valor, maps[2], maps[3]),
            7 => new AuthoritativeCatacombsQuestLayout(false, false, Blind, maps[0], maps[1]),
            _ => null,
        };
        return layout?.Monsters(default).Select(entry => entry.Type).Distinct().Order().ToArray() ?? [];
    }

    internal AuthoritativeCatacombsQuestLayout ForDepth(int depth, AuthoritativeNativeCampaign campaign)
        => depth switch {
            5 => new(campaign.IsSelected(MagicRock), false, campaign.IsSelected(Valor) ? Valor : 0, maps[2], maps[3]),
            6 => new(false, false, campaign.IsSelected(Chamber) ? Chamber : 0, maps[5], maps[4]),
            7 => new(false, false, campaign.IsSelected(Blind) ? Blind : 0, maps[0], maps[1]),
            8 => new(false, campaign.IsSelected(Zhar), 0, null, null) { ZharSpeechTicks = zharSpeechTicks },
            _ => throw new ArgumentOutOfRangeException(nameof(depth)),
        };
}

internal sealed record AuthoritativeCatacombsQuestLayout(bool Rock, bool Zhar, uint SetPieceQuest,
    AuthoritativeDunMapAsset? InitialMap, AuthoritativeDunMapAsset? QuestMap)
{
    internal int ZharSpeechTicks { get; init; }
    internal bool HasSetPiece => SetPieceQuest != 0;
    internal bool HasActors => SetPieceQuest is AuthoritativeCatacombsQuestAssets.Blind or AuthoritativeCatacombsQuestAssets.Valor;

    internal IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> Monsters(AuthoritativeCatacombsRectangle area)
        => HasActors ? Placements(area, QuestMap!.MonsterLayer, QuestMap.TileWidth, monster: true) : [];

    internal IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> Objects(AuthoritativeCatacombsRectangle area)
        => HasActors ? Placements(area, QuestMap!.ObjectLayer, QuestMap.TileWidth, monster: false) : [];

    private static IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> Placements(
        AuthoritativeCatacombsRectangle area, IReadOnlyList<ushort> layer, int width, bool monster)
    {
        var conversion = monster ? AuthoritativeHellPopulationLayout.MonstConvTbl : AuthoritativeHellPopulationLayout.ObjTypeConv;
        for (var cell = 0; cell < layer.Count; cell++) {
            var id = (byte)layer[cell];
            if (id == 0)
                continue;
            var index = monster ? id - 1 : id;
            if (index >= conversion.Length || conversion[index] < 0)
                throw new InvalidDataException($"Invalid native Catacombs DUN {(monster ? "monster" : "object")} ID {id}.");
            yield return (conversion[index], new(16 + area.X * 2 + cell % width, 16 + area.Y * 2 + cell / width));
        }
    }
}
