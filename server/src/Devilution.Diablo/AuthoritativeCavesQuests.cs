using Devilution.Data;
using Devilution.Domain;

namespace Devilution.Diablo;

internal sealed class AuthoritativeCavesQuests(AuthoritativeNativeCampaign campaign, ushort[] anvil)
{
    private readonly ushort[] anvilTiles = anvil;

    internal const uint Mushroom = 3002, Anvil = 3011;
    internal const int AnvilItem = 16, MushroomItem = 17, Brain = 18, FungalTome = 19, SpectralElixir = 20;
    internal const int GriswoldEdgeItem = 31; // IDI_GRISWOLD
    internal const int GriswoldEdge = 8;
    internal const uint GriswoldEdgeStableId = 119;
    internal const int MushroomPatch = 94;

    internal const int TomeSpawned = 1, TomeGiven = 2, MushroomSpawned = 3, MushroomPicked = 4,
        MushroomGiven = 5, BrainSpawned = 6, BrainGiven = 7;

    internal bool HasMushroom => campaign.IsSelected(Mushroom);
    internal bool HasAnvil => campaign.IsSelected(Anvil);
    internal bool MultiplayerQuests => campaign.GameMode == DiabloGameMode.Multiplayer && campaign.Mode == NativeQuestMode.Full;

    internal static AuthoritativeCavesQuests? Load(ComposedContent content, AuthoritativeNativeCampaign campaign)
        => content.TryGetAsset(NativeCampaignContent.AnvilAsset, out var asset)
            ? new(campaign, ReadAnvil(asset.Contents.Span))
            : null;

    internal static ushort[] ReadAnvil(ReadOnlySpan<byte> bytes)
    {
        var map = AuthoritativeDunMapAsset.Load(NativeCampaignContent.AnvilAsset, bytes.ToArray());
        if (map.MegaWidth != 9 || map.MegaHeight != 9
            || map.TileLayer.Any(tile => tile > AuthoritativeCavesGenerationResult.NativeMegaTileCount))
            throw new InvalidDataException("Native Anvil requires its bounded 9x9 coarse DUN layer.");
        return [9, 9, .. map.TileLayer];
    }

    internal static AuthoritativeCavesGenerationResult Generate(int depth, uint seed, AuthoritativeCavesEntry entry,
        uint? retainedLevelSeed, AuthoritativeCavesQuests? quests)
        => depth == 10 && quests?.HasAnvil == true
            ? AuthoritativeCavesGenerator.GenerateWithAnvil(seed, entry, quests.anvilTiles, retainedLevelSeed)
            : AuthoritativeCavesGenerator.Generate(depth, seed, entry, retainedLevelSeed);
}
