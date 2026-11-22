using Devilution.Data;
using Devilution.Domain;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeCampaignCathedralTests
{
    private static readonly string Fixtures = Path.Combine(
        EnumerableParents(new DirectoryInfo(AppContext.BaseDirectory))
            .First(directory => File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))).FullName,
        "test", "fixtures");
    internal static readonly ContentPack QuestPack = AuthoritativeCathedralQuestPieces.CreatePack(ReadQuestAsset, Speech);
    private static TsvTable Speech => TsvTable.Parse(AuthoritativeCathedralQuestPieces.SpeechTable,
        "gharbad_ticks\tsnotspill_ticks\n3\t4\n");

    private static byte[] ReadQuestAsset(string path) => File.ReadAllBytes(Path.Combine(Fixtures, path));

    internal static void WriteQuestPack(string profile)
        => Godevilution.Tools.Setup.NativeSetupBuilder.WriteCathedralQuestPack(profile, ReadQuestAsset, Speech);
    private static readonly AuthoritativeCathedralQuestPieces QuestPieces = AuthoritativeCathedralQuestPieces.LoadOptional(
        ComposedContent.Compose(new ContentManifest(QuestPack.Id, QuestPack.Version, [QuestPack])))!;

    [Theory]
    [InlineData(2, 1383137027U, 57, 74, 57, 79)]
    [InlineData(4, 902156014U, 75, 56, 51, 59)]
    public void QuestGenerationMatchesTheBundledNativeDungeon(int depth, uint seed, int mainX, int mainY, int exitX, int exitY)
    {
        // test/level_l1_test.cpp uses poisoned water without Butcher on L2
        // and enables Ogden's Sign on L4 in these exact fixtures.
        var policy = AuthoritativeCathedralDepthGenerationPolicy.QuestDisabledOriginalDiabloStairs;
        var quests = QuestPieces.ForDepth(new AuthoritativeNativeCampaign(0, NativeQuestMode.Full, DiabloGameMode.SinglePlayer), depth);
        if (depth == 2) quests = quests with { Butcher = null };
        var path = Path.Combine(Fixtures, "diablo", $"{depth}-{seed}.dun");
        var expected = AuthoritativeDunMapAsset.Load(path, File.ReadAllBytes(path));
        var main = AuthoritativeCathedralLevel1Generator.GenerateDepth(depth, seed, AuthoritativeCathedralEntry.Main, policy, quests);
        var previous = AuthoritativeCathedralLevel1Generator.GenerateDepth(depth, seed, AuthoritativeCathedralEntry.Previous, policy, quests);
        Assert.Equal(expected.TileLayer, main.MegaTiles);
        Assert.Equal(expected.TransparencyLayer, main.NativeTransparency);
        Assert.Equal(new AuthoritativeCathedralPoint(mainX, mainY), main.EntryPosition);
        Assert.Equal(new AuthoritativeCathedralPoint(exitX, exitY), previous.EntryPosition);
        Assert.Equal(main.FinalRandomState, previous.FinalRandomState);
        if (depth == 2)
            Assert.Equal(new AuthoritativeCathedralPoint(49, 88), main.QuestSites!.Entrance);
    }

    [Fact]
    public void GeneratesButcherAndLeoricFromTheSelectedNativeChambers()
    {
        var campaign = new AuthoritativeNativeCampaign(0, NativeQuestMode.Full, DiabloGameMode.SinglePlayer);
        var policy = AuthoritativeCathedralDepthGenerationPolicy.QuestDisabledOriginalDiabloStairs;
        var butcher = AuthoritativeCathedralLevel1Generator.GenerateDepth(2, campaign.SeedForDepth(2),
            AuthoritativeCathedralEntry.Main, policy, QuestPieces.ForDepth(campaign, 2));
        var butcherRoom = butcher.QuestSites!.Room!.Value;
        Assert.Equal(82, butcher.GetMegaTile(butcherRoom.X + 1, butcherRoom.Y + 1));
        Assert.Equal(butcher.NextTransparencyValue - 1, butcher.GetTransparency(butcherRoom.X * 2 + 3, butcherRoom.Y * 2 + 3));

        var leoric = AuthoritativeCathedralLevel1Generator.GenerateDepth(3, campaign.SeedForDepth(3),
            AuthoritativeCathedralEntry.Main, policy, QuestPieces.ForDepth(campaign, 3));
        var leoricRoom = leoric.QuestSites!.Room!.Value;
        Assert.Equal(195, leoric.GetMegaTile(leoricRoom.X + 5, leoricRoom.Y + 2));
        Assert.Equal(new AuthoritativeCathedralPoint(leoricRoom.X * 2 + 28, leoricRoom.Y * 2 + 23),
            leoric.QuestSites.Entrance);
    }

    private static IEnumerable<DirectoryInfo> EnumerableParents(DirectoryInfo start)
    {
        for (var directory = start; directory is not null; directory = directory.Parent)
            yield return directory;
    }
}
