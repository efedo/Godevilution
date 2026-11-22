using Devilution.Data;
using Devilution.Domain;

namespace Devilution.Diablo;

/** Setup-supplied Cathedral DUNs. The ordinary profile does not compose this pack. */
public sealed class AuthoritativeCathedralQuestPieces
{
    public const string SidecarDirectory = "native_cathedral_quests";
    public const string PackId = "devilution.native.cathedral.quests";
    public const string SpeechTable = "cathedral_quests/speech.tsv";
    public static IReadOnlyList<string> SourcePaths { get; } = Array.AsReadOnly(new[] {
        "levels/l1data/rnd6.dun", "levels/l1data/skngdo.dun", "levels/l1data/banner2.dun", "levels/l1data/banner1.dun",
    });

    private readonly AuthoritativeDunMapAsset butcher;
    private readonly AuthoritativeDunMapAsset leoric;
    private readonly AuthoritativeDunMapAsset banner;
    private readonly AuthoritativeDunMapAsset replacement;

    private readonly int gharbadSpeechTicks, snotspillSpeechTicks;

    private AuthoritativeCathedralQuestPieces(IReadOnlyList<ContentAsset> assets, TsvTable? speech = null)
    {
        if (speech is not null) {
            var row = speech.Rows.Single();
            gharbadSpeechTicks = row.RequiredInt32("gharbad_ticks");
            snotspillSpeechTicks = row.RequiredInt32("snotspill_ticks");
            if (gharbadSpeechTicks is < 1 or > 255 || snotspillSpeechTicks is < 1 or > 255)
                throw new InvalidDataException("Native Cathedral speech duration is outside its allowed tick range.");
        }
        butcher = Load(0, 6, assets);
        leoric = Load(1, 7, assets);
        banner = Load(2, 8, assets);
        replacement = Load(3, 8, assets);
    }

    public static ContentPack CreatePack(Func<string, byte[]> read, TsvTable? speech = null)
        => CreatePack(read, speech, includeCaves: false);

    public static ContentPack CreatePack(Func<string, byte[]> read, TsvTable? speech, bool includeCaves)
    {
        var assets = SourcePaths.Select(path => new ContentAsset(AssetPath(path), read(path))).ToArray();
        _ = new AuthoritativeCathedralQuestPieces(assets, speech);
        if (includeCaves) {
            var data = read(NativeCampaignContent.AnvilSource);
            _ = AuthoritativeCavesQuests.ReadAnvil(data);
            assets = [.. assets, new(NativeCampaignContent.AnvilAsset, data)];
        }
        return new ContentPack(PackId, "1.0.0", speech is null ? [] : [speech], assets: assets);
    }

    internal static AuthoritativeCathedralQuestPieces? LoadOptional(ComposedContent content)
        => content.TryGetAsset(AssetPath(SourcePaths[0]), out _)
            ? new(SourcePaths.Select(path => content.GetRequiredAsset(AssetPath(path))).ToArray(),
                content.TryGetTable(SpeechTable, out var speech) ? speech : null)
            : null;

    public static AuthoritativeCathedralQuestPieces LoadDirectory(string directory)
    {
        var pack = ContentPackLoader.LoadManifestDirectory(directory);
        if (pack.Id != PackId)
            throw new InvalidDataException($"Expected Cathedral quest content pack '{PackId}', got '{pack.Id}'.");
        return LoadOptional(ComposedContent.Compose(new ContentManifest(pack.Id, pack.Version, [pack])))
            ?? throw new InvalidDataException("The native Cathedral quest pack is missing its room maps.");
    }

    /** SetMapMonsters loads the L4 replacement map, including monsters outside the ordinary pool. */
    public IReadOnlyList<int> MapMonsterTypes(int depth)
        => depth == 4
            ? replacement.MonsterLayer.Select(id => (byte)id).Where(id => id != 0)
                .Distinct().Select(BannerMonsterType).ToArray()
            : [];

    // quests.cpp Quest::IsAvailable; the campaign has already applied the vanilla quest pools.
    internal AuthoritativeCathedralQuestFloor ForDepth(AuthoritativeNativeCampaign campaign, int depth)
        => new(
            Butcher: depth == 2 && campaign.IsSelected(AuthoritativeNativeCampaign.Butcher) ? butcher : null,
            Water: depth == 2 && campaign.IsSelected(AuthoritativeNativeCampaign.PoisonedWater),
            Leoric: depth == 3 && campaign.Mode != NativeQuestMode.Multiplayer && campaign.IsSelected(campaign.LeoricQuestId) ? leoric : null,
            Sign: depth == 4 && campaign.IsSelected(3008) ? banner : null,
            SignReplacement: depth == 4 && campaign.IsSelected(3008) ? replacement : null,
            Gharbad: depth == 4 && campaign.IsSelected(3003), gharbadSpeechTicks, snotspillSpeechTicks) {
                MultiplayerKing = depth == 3 && campaign.SetLevelsEnabled && campaign.Mode == NativeQuestMode.Multiplayer,
            };

    // monsters.cpp SetMapMonsters reads the low byte and indexes MonstConvTbl at id - 1.
    internal static int BannerMonsterType(byte id)
    {
        var conversion = AuthoritativeHellPopulationLayout.MonstConvTbl;
        if (id == 0 || id > conversion.Length || conversion[id - 1] < 0)
            throw new InvalidDataException($"Unknown native banner monster conversion {id}.");
        return conversion[id - 1];
    }

    internal static bool IsSupplied(ComposedContent content)
        => content.TryGetAsset(AssetPath(SourcePaths[0]), out _);

    private static string AssetPath(string path) => "cathedral_quests/" + path;

    private static AuthoritativeDunMapAsset Load(int index, int size, IReadOnlyList<ContentAsset> assets)
    {
        var asset = assets[index];
        var parsed = AuthoritativeDunMapAsset.Load(asset.SourcePath, asset.Contents);
        if (parsed.MegaWidth != size || parsed.MegaHeight != size || parsed.TileLayer.Any(tile => tile > 206))
            throw new InvalidDataException($"Invalid native Cathedral quest room {asset.SourcePath}.");
        return parsed;
    }
}

internal sealed record AuthoritativeCathedralQuestFloor(
    AuthoritativeDunMapAsset? Butcher, bool Water, AuthoritativeDunMapAsset? Leoric,
    AuthoritativeDunMapAsset? Sign, AuthoritativeDunMapAsset? SignReplacement, bool Gharbad,
    int GharbadSpeechTicks, int SnotspillSpeechTicks)
{
    internal bool MultiplayerKing { get; init; }
    internal const uint SignId = 3008;
    internal const int SignChest = 97; // OBJ_SIGNCHEST
    internal const uint GharbadId = 3003;
    internal const int ButcherUnique = 9, SnotspillUnique = 3, GharbadUnique = 0;
    internal AuthoritativeDunMapAsset? Room => Butcher ?? Leoric ?? Sign;
}

internal sealed record AuthoritativeCathedralQuestSites(
    AuthoritativeCathedralQuestFloor Floor,
    AuthoritativeCathedralPoint? Room,
    AuthoritativeCathedralPoint? Entrance)
{
    internal AuthoritativeCathedralPopulationPoint RoomWorld(int x, int y)
        => new(Room!.Value.X * 2 + 16 + x, Room.Value.Y * 2 + 16 + y);
}
