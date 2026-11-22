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
        => Godevilution.Tools.Setup.NativeSetupBuilder.WriteCathedralQuestPack(profile, ReadQuestAsset, Speech, includeCaves: true,
            hellSpeech: TsvTable.Parse(NativeCampaignContent.HellSpeechTable, "warlord_ticks\tlachdanan_ticks\n4\t5\n"));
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

    [Theory]
    [InlineData(13, 12)] // Red Fallen One
    [InlineData(31, 31)] // Unseen
    [InlineData(16, 15)] // Dark One
    [InlineData(50, 52)] // Overlord
    public void BannerMonstersUseNativeDunConversions(byte dunId, int nativeType)
        => Assert.Equal(nativeType, AuthoritativeCathedralQuestPieces.BannerMonsterType(dunId));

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

    [Fact]
    public void QuestDisabledOgdenKeepsHisAuthoredGreetingAfterL4()
    {
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(Fixtures, "..", "..", "server", "content", "base"));
        var active = DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack])));
        var sim = active.Simulation;
        var template = active.PlayerLoadouts.CreateTemplate("quest-cathedral", 0, null, null, null,
            startingLevelId: 0, startingPositionX: 55, startingPositionY: 61);
        var runtime = sim.CreateRuntime(template);
        var player = runtime.Read("quest-cathedral", value => value);
        player.EntityId = 0x70000001;
        player.MarkLevelVisited(1);
        player.MarkLevelVisited(4);
        var sign = sim.WorldState.Quests[AuthoritativeCathedralQuestFloor.SignId];
        Assert.False(string.IsNullOrEmpty(sign.CompletionUniqueIdentity));
        var before = (sign.Active, sign.Logged, sign.Variable1, sign.Variable2);

        var result = sim.Execute(player, new DiabloTalkToTownerIntent(3), 1, [player]);

        Assert.True(result.Succeeded);
        Assert.Equal(160, Assert.Single(result.Events).MessageId);
        Assert.Equal(before, (sign.Active, sign.Logged, sign.Variable1, sign.Variable2));
    }

    [Theory]
    [InlineData(0U, NativeQuestMode.Full)]
    [InlineData(1U, NativeQuestMode.Full)]
    [InlineData(0U, null)]
    public void CathedralStoryBookUsesTheCampaignsLastLevelSeed(uint seed, NativeQuestMode? mode)
    {
        var active = ActivateCathedral(seed, mode);
        var runtime = Start(active);
        var sim = active.Simulation;
        var player = runtime.Read("quest-cathedral", value => value);
        var tick = 1UL;
        for (uint depth = 1; depth <= 4; depth++) Enter(sim, runtime, player, depth, ref tick);
        var raw = sim.WorldState.NativePopulationForLevel(4)!.InitialState;
        var book = Assert.Single(raw.ActiveObjectIds.Take(raw.ActiveObjectCount)
            .Select(slot => raw.ObjectSlots[slot]), value => value.Type == 86);
        var storySeed = mode.HasValue ? AuthoritativeNativeCampaign.CreateDungeonSeeds(seed)[16] : 0x13579BDF;
        var row = (int)((storySeed >> 16) % 3);
        // objects.cpp StoryText[][0] is TEXT_BOOK11, TEXT_BOOK21, TEXT_BOOK31.
        var messages = new[] { 249, 252, 255 };
        Assert.Equal((row, messages[row], (uint)(5 - 2 * row), 6 - 2 * row),
            (book.Var1, book.Var2, book.AnimFrame, book.Var4));
    }

    private static IEnumerable<DirectoryInfo> EnumerableParents(DirectoryInfo start)
    {
        for (var directory = start; directory is not null; directory = directory.Parent)
            yield return directory;
    }
}
