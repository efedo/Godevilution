namespace Devilution.Data;

/** The private quest pack is outside the ordinary profile identity. */
public static class NativeCampaignContent
{
    public const string AnvilSource = "levels/l3data/anvil.dun";
    public const string AnvilAsset = "cathedral_quests/" + AnvilSource;
    public const string HellSpeechTable = "hell_quests/speech.tsv";

    public static IEnumerable<ContentPack> RetainedQuestPacks(ContentPack pack)
    {
        if (pack.Tables.Any(table => table.SourcePath == HellSpeechTable)) {
            pack = new(pack.Id, pack.Version, pack.Tables.Where(table => table.SourcePath != HellSpeechTable).ToArray(),
                pack.Dependencies, pack.Overlays, pack.Schema, pack.DependencyConstraints, pack.Assets);
            yield return pack;
        }
        if (pack.Assets.Any(asset => asset.SourcePath == AnvilAsset))
            yield return WithoutCavesQuests(pack);
    }

    public static ContentPack WithoutCavesQuests(ContentPack pack)
        => new(pack.Id, pack.Version, pack.Tables, pack.Dependencies, pack.Overlays, pack.Schema,
            pack.DependencyConstraints, pack.Assets.Where(asset => asset.SourcePath != AnvilAsset).ToArray());
}
