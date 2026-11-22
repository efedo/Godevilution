namespace Devilution.Data;

/** The private quest pack is outside the ordinary profile identity. */
public static class NativeCampaignContent
{
    public const string AnvilSource = "levels/l3data/anvil.dun";
    public const string AnvilAsset = "cathedral_quests/" + AnvilSource;

    public static ContentPack WithoutCavesQuests(ContentPack pack)
        => new(pack.Id, pack.Version, pack.Tables, pack.Dependencies, pack.Overlays, pack.Schema,
            pack.DependencyConstraints, pack.Assets.Where(asset => asset.SourcePath != AnvilAsset).ToArray());
}
