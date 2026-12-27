using System.Buffers.Binary;
using Devilution.Data;
using Devilution.Domain;
using Devilution.Domain.Inventory;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Godevilution.Tools.Archive;
using Godevilution.Tools.Setup;
using Xunit;
using static Devilution.Diablo.AuthoritativeBetrayer;

namespace Devilution.Diablo.Tests;

public sealed class NativeCampaignBetrayerTests
{
    private const string Hero = "betrayer";
    private const uint Lair = NativeSetLevelPresentation.BetrayerLevelId;
    private const uint Seed = 0;
    private static readonly NativeBetrayerTiming Timing = new(5, 4);

    [Fact]
    public void CainAndTheLairRetainBothCheckpointsAndUnlockTheExactL15Gate()
    {
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        VerifySinglePlayerBetrayerJourney(Content(profile));
    }

    private static void VerifySinglePlayerBetrayerJourney(ComposedContent content)
    {
        var f = new Campaign(content);
        var timing = f.World.NativeCampaign!.Betrayer!;
        f.EnterHell();
        var enter = f.Warp(15, Lair);
        var pentagram = f.Warp(15, 16);
        var closed = f.World.FindLevelGeometry(15)!.NativePieceLayer.ToArray();
        Assert.False(f.Trigger(enter).Succeeded);
        Assert.False(f.Trigger(pentagram).Succeeded);
        Assert.DoesNotContain((ushort)369, closed);
        var stand = Assert.Single(f.World.Objects.Values, obj => obj.LevelId == 15 && obj.NativeObjectId == StaffStand);
        f.StandBy(stand.PositionX, stand.PositionY);
        Assert.True(f.Execute(new DiabloOperateObjectIntent(stand.EntityId)).Succeeded);
        Assert.True(stand.Activated);
        Assert.False(f.Execute(new DiabloOperateObjectIntent(stand.EntityId)).Succeeded);
        f.Advance(30);
        var staff = Assert.Single(f.World.WorldItems.Values, item => item.State.ItemIndex == StaffIndex);
        Assert.Equal(StaffStableId, staff.State.StableItemId);
        f.StandBy(staff.PositionX, staff.PositionY);
        Assert.True(f.Execute(new DiabloPickupWorldItemIntent(staff.EntityId)).Succeeded);
        f.Enter(14);
        f.Enter(13);
        f.Enter(0);
        Assert.Equal(CainIntroduction, f.SpeakToCain().MessageId);
        Assert.True(f.Quest.Logged);
        Assert.Equal(2, f.Quest.Variable1);
        Assert.DoesNotContain(f.Player.Inventory, item => item.State.ItemIndex == StaffIndex);
        Assert.Contains(f.World.DrainNativeAudio(f.Player.EntityId), cue => cue.SoundId == "sfx/Cain36");

        f.EnterHell();
        Assert.Equal(3, f.Quest.Variable1);
        Assert.False(f.Trigger(pentagram).Succeeded);
        Assert.True(f.Trigger(enter).Succeeded);
        f.Advance(12);
        Assert.Equal((Lair, 35, 36), (f.Player.LevelId, f.Player.PositionX, f.Player.PositionY));
        var exit = f.Warp(Lair, 15);
        Assert.False(f.Trigger(exit).Succeeded);
        Assert.Equal(Greeting, f.Actor(Lazarus).DialogueMessageId);
        foreach (var (x, y, sx, sy) in new[] { (26, 45, 27, 29), (45, 46, 43, 29) }) {
            var book = f.World.Objects.Values.Single(row => row.LevelId == Lair && (row.PositionX, row.PositionY) == (x, y));
            f.Place(x + 1, y);
            Assert.False(f.Execute(new DiabloOperateObjectIntent(book.EntityId)).Succeeded);
            f.Place(x, y + 1);
            Assert.True(f.Execute(new DiabloOperateObjectIntent(book.EntityId)).Succeeded);
            f.Advance(12);
            Assert.Equal((sx, sy), (f.Player.PositionX, f.Player.PositionY));
        }
        f.Resume();
        Assert.Equal(3, f.Quest.Variable1);
        Assert.Equal(Greeting, f.Actor(RedVex).DialogueMessageId);
        Assert.Equal(2, f.World.Objects.Values.Count(row => row.LevelId == Lair && row.NativeObjectId == 25 && row.Activated));
        var circle = Assert.Single(f.World.Objects.Values, row => row.LevelId == Lair
            && (row.PositionX, row.PositionY) == (35, 36));
        var idleFrame = circle.AnimationFrame;
        f.Place(35, 36);
        f.Advance(1);
        Assert.Equal(4, f.Quest.Variable1);
        Assert.Equal(idleFrame + 1, circle.AnimationFrame);
        Assert.Equal((35, 46), (f.Player.PositionX, f.Player.PositionY));
        f.Advance(1);
        Assert.Equal(idleFrame, circle.AnimationFrame);
        Assert.Equal(5, f.Quest.Variable1);
        Assert.Equal(AuthoritativeMonsterDialogueState.Inquiring, f.Actor(Lazarus).DialogueState);
        Assert.DoesNotContain(f.World.DrainNativeAudio(f.Player.EntityId), cue => cue.SoundId == "sfx/LazarusGreeting");
        var livePieces = f.World.FindLevelGeometry(Lair)!.NativePieceLayer.ToArray();
        f.VerifyReplayRetainsTheLiveCheckpoint();
        f.Resume(expectLairResync: true);
        var resumedPieces = f.World.FindLevelGeometry(Lair)!.NativePieceLayer;
        var changedTiles = Enumerable.Range(0, livePieces.Length)
            .Where(cell => livePieces[cell] != resumedPieces[cell]).ToArray();
        Assert.NotEmpty(changedTiles);
        foreach (var cell in changedTiles) {
            Assert.InRange(cell % 112, 18, 57);
            Assert.InRange(cell / 112, 38, 53);
        }
        f.Advance((uint)timing.MovieTicks);
        Assert.Equal(5, f.Quest.Variable1);
        Assert.Equal(AuthoritativeMonsterDialogueState.Unspecified, f.Actor(Lazarus).DialogueState);
        Assert.Contains(f.World.DrainNativeAudio(f.Player.EntityId), cue => cue.SoundId == "sfx/LazarusGreeting");
        f.Advance((uint)timing.GreetingTicks + 1);
        Assert.Equal(6, f.Quest.Variable1);
        Assert.Equal(0, f.Actor(Lazarus).DialogueMessageId);

        foreach (var unique in new[] { RedVex, BlackJade, Lazarus }) f.Defeat(unique);
        Assert.True(f.Quest.Completed);
        Assert.Equal(7, f.Quest.Variable1);
        Assert.Equal(3, f.Quest.Variable2);
        Assert.True(f.World.Quests[DiabloQuestId].Active);
        f.Resume();
        Assert.Empty(f.World.CombatTargets.Values.Where(actor => actor.LevelId == Lair && f.World.IsNativeBetrayerActor(actor)));
        Assert.Contains((ushort)369, f.World.FindLevelGeometry(15)!.NativePieceLayer);
        Assert.True(f.Trigger(exit).Succeeded);
        Assert.Equal((15U, enter.TriggerX + 1, enter.TriggerY + 1), (f.Player.LevelId, f.Player.PositionX, f.Player.PositionY));
        f.Advance(12);
        Assert.True(f.Trigger(pentagram).Succeeded);
        Assert.Equal(16U, f.Player.LevelId);
        Assert.Single(f.World.CombatTargets.Values, f.World.IsNativeDiablo);
        var finalFloor = f.World.NativePopulationForLevel(16)!;
        Assert.Equal(4, f.World.Objects.Values.Count(value => value.LevelId == 16 && finalFloor.OwnsDiabloSeal(value.EntityId)));
    }

    [Fact]
    public void LairTownPortalRoundTripUsesTheNativeArrivalAndKeepsTheGreetedQuest()
    {
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var f = new Campaign(Content(profile));
        f.ReachLairAfterGreeting();
        var lazarus = f.Actor(Lazarus);
        var dialogueState = lazarus.DialogueState;
        var actors = f.World.CombatTargets.Values.Count(actor => actor.LevelId == Lair && f.World.IsNativeBetrayerActor(actor));
        var pieces = f.World.FindLevelGeometry(Lair)!.NativePieceLayer.ToArray();
        Assert.False(f.World.OwnsNativePopulationLevel(Lair));

        var portal = f.CastTownPortal();
        Assert.Equal(Lair, portal.SourceLevelId);
        var townX = AuthoritativePortalRules.GetTownPositionX(f.Player.EntityId);
        Assert.Equal((townX, AuthoritativePortalRules.TownPositionY), (portal.DestinationPositionX, portal.DestinationPositionY));

        // portal.cpp GetPortalLvlPos shifts the Town arrival southeast for set levels too.
        f.Place(portal.SourcePositionX, portal.SourcePositionY);
        var toTown = f.Execute(new DiabloUsePortalIntent(portal.PortalId));
        Assert.True(toTown.Succeeded, toTown.Failure?.ToString());
        Assert.Equal((0U, townX + 1, AuthoritativePortalRules.TownPositionY + 1), (f.Player.LevelId, f.Player.PositionX, f.Player.PositionY));
        f.Advance(2);
        Assert.Equal((6, 3), (f.Quest.Variable1, f.Quest.Variable2));

        f.Place(portal.DestinationPositionX, portal.DestinationPositionY);
        var back = f.Execute(new DiabloUsePortalIntent(portal.PortalId));
        Assert.True(back.Succeeded, back.Failure?.ToString());
        Assert.Equal((Lair, portal.SourcePositionX, portal.SourcePositionY), (f.Player.LevelId, f.Player.PositionX, f.Player.PositionY));
        Assert.Empty(f.World.Portals);
        // ResyncBetrayerOnArrival: Variable2 3 and the lair redrawn as on a reload; no actor respawns or dialogue reset.
        Assert.Equal((6, 3), (f.Quest.Variable1, f.Quest.Variable2));
        Assert.False(f.Quest.Completed);
        Assert.Equal(0, lazarus.DialogueMessageId);
        Assert.Equal(dialogueState, lazarus.DialogueState);
        Assert.Same(lazarus, f.Actor(Lazarus));
        Assert.Equal(actors, f.World.CombatTargets.Values.Count(actor => actor.LevelId == Lair && f.World.IsNativeBetrayerActor(actor)));
        var resynced = f.World.FindLevelGeometry(Lair)!.NativePieceLayer;
        var changed = Enumerable.Range(0, pieces.Length).Where(cell => pieces[cell] != resynced[cell]).ToArray();
        Assert.NotEmpty(changed);
        foreach (var cell in changed) {
            Assert.InRange(cell % 112, 18, 57);
            Assert.InRange(cell / 112, 38, 53);
        }
        f.Advance(2);
        // The arrival resync already matches a reload's ResyncQuests, so a resume changes nothing.
        f.Resume();
    }

    // players.cpp syncInitialPosition: an owner returning to an occupied cast tile takes the first free native offset.
    [Fact]
    public void LairTownPortalReturnSearchesPastAnOccupiedCastTile()
    {
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var f = new Campaign(Content(profile));
        f.ReachLairAfterGreeting();
        var owner = f.Player.EntityId;
        var townX = AuthoritativePortalRules.GetTownPositionX(owner);
        var lazarus = f.Actor(Lazarus);
        var portal = new AuthoritativePortal(77, Lair, lazarus.PositionX, lazarus.PositionY, 0, townX, AuthoritativePortalRules.TownPositionY) {
            OwnerEntityId = owner, Bidirectional = true, RemainingTicks = 1,
        };
        f.World.Portals.Add(portal.PortalId, portal);
        f.Player.LevelId = 0;
        f.Place(townX, AuthoritativePortalRules.TownPositionY);
        var expected = new[] { (1, 0), (0, 1), (1, 1), (2, 0), (0, 2), (1, 2), (2, 1) }
            .Select(offset => (X: lazarus.PositionX + offset.Item1, Y: lazarus.PositionY + offset.Item2))
            .First(cell => f.World.IsWalkable(Lair, cell.X, cell.Y) && !f.World.CombatTargets.Values.Any(actor => actor.LevelId == Lair
                && actor.HitPointsQ6 >= 64 && (actor.PositionX, actor.PositionY) == cell));
        var back = f.Execute(new DiabloUsePortalIntent(portal.PortalId));
        Assert.True(back.Succeeded, back.Failure?.ToString());
        Assert.Equal((Lair, expected.X, expected.Y), (f.Player.LevelId, f.Player.PositionX, f.Player.PositionY));
        Assert.Equal((6, 3), (f.Quest.Variable1, f.Quest.Variable2));
    }

    // quests.cpp GetMapReturnPosition and players.cpp InitPlayer always places the hero, so an L15 monster on the return tile must not trap him.
    [Fact]
    public void LairReturnPortalSearchesPastAnOccupiedL15Tile()
    {
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var f = new Campaign(Content(profile));
        f.ReachLairAfterGreeting();
        foreach (var unique in new[] { RedVex, BlackJade, Lazarus }) f.Defeat(unique);
        var exit = f.Warp(Lair, 15);
        var blocker = f.World.CombatTargets.Values.First(actor => actor.LevelId == 15 && !actor.IsPlayerMinion && actor.HitPointsQ6 >= 64);
        (blocker.PositionX, blocker.PositionY) = (exit.TargetX, exit.TargetY);
        Assert.True(f.World.IsOccupied(15, exit.TargetX, exit.TargetY, [f.Player], f.Player.EntityId));
        // Recordings made before the fix keep the refusal.
        f.Simulation.UseSoundRandomForReplay(10);
        Assert.Equal(DiabloRuleFailure.NotAllowed, f.Trigger(exit).Failure);
        Assert.Equal(Lair, f.Player.LevelId);
        f.Simulation.UseSoundRandomForReplay(11);
        var result = f.Trigger(exit);
        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.Equal(15U, f.Player.LevelId);
        Assert.NotEqual((exit.TargetX, exit.TargetY), (f.Player.PositionX, f.Player.PositionY));
        Assert.InRange(Math.Max(Math.Abs(f.Player.PositionX - exit.TargetX), Math.Abs(f.Player.PositionY - exit.TargetY)), 1, 2);
        Assert.False(f.World.IsOccupied(15, f.Player.PositionX, f.Player.PositionY, [f.Player], f.Player.EntityId));
        Assert.True(f.World.IsWalkable(15, f.Player.PositionX, f.Player.PositionY));
    }

    [Fact]
    public void AUniqueDroppedBetweenTwoFirstEntriesStillLoads()
    {
        // Seed 0's Diablo journey: a monster dropped unique 39 on one floor before the next was entered, and the save was refused.
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var campaign = new Campaign(Content(profile));
        campaign.Enter(13);
        campaign.RememberUniqueDrop(39);
        campaign.Resume();
        campaign.Enter(14);
        campaign.Resume();
        campaign.Enter(15);
        campaign.RememberUniqueDrop(40);
        campaign.Resume();
        Assert.Equal([39, 40], campaign.World.CaptureCathedralItems()!.UniqueItemFlags.Intersect([39, 40]));
    }

    [Fact]
    public void LeoricTombTownPortalUsesTheNativeArrivalBothWays()
    {
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var f = new Campaign(Content(profile));
        f.Enter(1);
        f.Enter(2);
        f.Enter(3);
        const uint tomb = 0x8000_0003;
        var enter = f.Trigger(f.Warp(3, tomb));
        Assert.True(enter.Succeeded, enter.Failure?.ToString());
        f.Advance(12);
        Assert.Equal(tomb, f.Player.LevelId);
        Assert.False(f.World.OwnsNativePopulationLevel(tomb));
        var portal = f.CastTownPortal();
        Assert.Equal(tomb, portal.SourceLevelId);
        var townX = AuthoritativePortalRules.GetTownPositionX(f.Player.EntityId);
        f.Place(portal.SourcePositionX, portal.SourcePositionY);
        Assert.True(f.Execute(new DiabloUsePortalIntent(portal.PortalId)).Succeeded);
        Assert.Equal((0U, townX + 1, AuthoritativePortalRules.TownPositionY + 1), (f.Player.LevelId, f.Player.PositionX, f.Player.PositionY));
        f.Advance(2);
        f.Place(portal.DestinationPositionX, portal.DestinationPositionY);
        Assert.True(f.Execute(new DiabloUsePortalIntent(portal.PortalId)).Succeeded);
        Assert.Equal((tomb, portal.SourcePositionX, portal.SourcePositionY), (f.Player.LevelId, f.Player.PositionX, f.Player.PositionY));
        Assert.Empty(f.World.Portals);
    }

    [Fact]
    public void StaffCanDropNorthwestOfAConsumedStandWithEveryOtherTileBlocked()
    {
        const uint level = 15;
        const int width = 112, x = 40, y = 40;
        var stand = new AuthoritativeWorldObject(2, StaffStand, level, x, y, nativeObjectId: StaffStand);
        var blocked = Enumerable.Repeat(true, width * width).ToArray();
        blocked[(y - 1) * width + x - 1] = false;
        blocked[y * width + x] = false;
        var objectRefs = new int[blocked.Length];
        objectRefs[y * width + x] = 1;
        var source = AuthoritativeCathedralItemRuntimeTestData.Profile();
        var catalog = source.ItemCatalog;
        var profile = source with {
            ItemCatalog = new(catalog.Items.Select(item => item.NativeItemIndex == StaffIndex ? item with { SpellId = 0 } : item),
                catalog.Prefixes, catalog.Suffixes, catalog.Uniques, catalog.Spells, catalog.CursorAnimations,
                catalog.GlyphWidths, catalog.Cursors, catalog.AlwaysMagicMiscIds, catalog.Rules, catalog.ReplacementGlyphWidth),
            InitialCheckpoint = source.InitialCheckpoint with {
                Levels = [source.InitialCheckpoint.Levels.Single() with { LevelId = level }],
            },
            NativeSpellBindings = new Dictionary<int, int> { [0] = 0, [1] = 101 },
            ItemBindings = new Dictionary<int, AuthoritativeCathedralItemContentBinding>(source.ItemBindings) {
                [StaffIndex] = new(StaffIndex, StaffStableId, "lazarus_staff"),
            },
            LevelProfiles = [source.LevelProfiles.Single() with {
                LevelId = level, SolidTiles = blocked, InitialObjectRefs = objectRefs,
                ObjectBindings = [new(0, stand.EntityId, StaffStand, x, y, true, 3)],
            }],
        };
        var options = CathedralItemLiveSimulationTests.Options(profile);
        var world = new DiabloWorldState(fallbackWidth: width, fallbackHeight: width, objects: [stand],
            fallbackBlockedCells: Enumerable.Range(0, blocked.Length).Where(cell => blocked[cell]));
        world.ConfigureCathedralItems(profile, null, options.NativeMonsterMetadataFingerprint, options.Items, options.Spells!);
        var hero = DiabloPlayerTemplate.CreateDefault(0, 64, 0, level).CreatePlayer();

        Assert.False(world.CanPutNativeItem(level, x - 1, y - 1));
        var loot = world.PrepareBetrayerStaff(stand, hero, [], Seed);
        Assert.True(loot.Loot.PlacementSucceeded);
        Assert.Equal((x - 1, y - 1), (loot.Projection!.Raw.PositionX, loot.Projection.Raw.PositionY));
        Assert.False(world.Objects[stand.EntityId].Activated);
        Assert.False(world.CanPutNativeItem(level, x - 1, y - 1));
        Assert.Empty(world.WorldItems);
    }

    [Fact]
    public void StandardMultiplayerFightsOnL15WithoutLairOrMovieWait()
    {
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var f = new Campaign(Content(profile), NativeQuestMode.Multiplayer);
        f.EnterHell();
        Assert.Null(f.World.NativeSetLevel(Lair));
        Assert.DoesNotContain(f.World.World!.WarpTargets, warp => warp.TargetLevelId == Lair);
        Assert.DoesNotContain(f.World.Objects.Values, value => value.NativeObjectId == StaffStand);
        var boss = f.Actor(Lazarus);
        Assert.Equal(15U, boss.LevelId);
        Assert.Equal(0, f.Actor(BlackJade).DialogueMessageId);
        Assert.Equal(0, f.Actor(RedVex).DialogueMessageId);
        var gate = f.Warp(15, 16);
        Assert.False(f.Trigger(gate).Succeeded);
        f.StandBy(boss.PositionX, boss.PositionY);
        f.Advance(1);
        Assert.Equal(6, f.Quest.Variable1);
        Assert.Equal(0, boss.DialogueMessageId);
        Assert.Contains(f.World.DrainNativeAudio(f.Player.EntityId), cue => cue.SoundId == "sfx/LazarusGreeting");
        f.Defeat(Lazarus);
        f.Resume();
        Assert.True(f.Quest.Completed);
        Assert.True(f.Trigger(gate).Succeeded);
    }

    [Fact]
    public void Schema24CampaignCheckpointKeepsItsOriginalOpenGateOnSchema25()
    {
        using var old = new NativeCampaignCatacombsTests.FloorAssetFixture();
        using var upgraded = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var f = new Campaign(Content(old, betrayer: false));
        f.EnterHell();
        Assert.Null(f.World.NativeSetLevel(Lair));
        f.ResumeFrom(Content(upgraded));
        Assert.Null(f.World.NativeSetLevel(Lair));
        Assert.Equal(0U, f.Warp(15, 16).RequiredQuestId);
        Assert.DoesNotContain(f.World.Objects.Values, row => row.NativeObjectId == StaffStand);
    }

    [Fact]
    public void MissingCinematicTimingDoesNotPublishAPartialBetrayerExtension()
    {
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        NativeCampaignSetLevelsTests.WriteSetLevelAssets(profile.ProfileDirectory);
        var root = Path.Combine(profile.ProfileDirectory, AuthoritativeSetLevelAssets.DirectoryName);
        var legacy = AuthoritativeSetLevelAssets.LoadDirectory(root).Fingerprint;
        WriteLairInputs(profile.ProfileDirectory);
        Assert.NotEqual(legacy, AuthoritativeSetLevelAssets.LoadDirectory(root).Fingerprint);
        Assert.Equal(legacy, AuthoritativeSetLevelAssets.LoadDirectory(root, includeBetrayer: false).Fingerprint);
        File.Delete(Path.Combine(root, NativeBetrayerTiming.FileName));
        Assert.Throws<InvalidDataException>(() => AuthoritativeSetLevelAssets.LoadDirectory(root));
    }

    [Fact(Explicit = true)]
    public void PrivateArchiveSetPiecesRunThroughProductionOwners()
    {
        var path = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_SOURCE_ARCHIVE");
        Assert.False(string.IsNullOrWhiteSpace(path));
        using var archive = MpqArchive.Open(path);
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var content = Content(profile);
        NativeSetupBuilder.ExportSetLevels(archive, Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "assets"), profile.ProfileDirectory);
        var root = Path.Combine(profile.ProfileDirectory, AuthoritativeSetLevelAssets.DirectoryName);
        var assets = AuthoritativeSetLevelAssets.LoadDirectory(root);
        Assert.NotNull(assets.BetrayerTiming);
        var map = assets.Load(NativeSetLevelRule.Betrayer, 123);
        foreach (var (x, y) in new[] { (26, 45), (45, 46) })
            Assert.Contains(map.Objects, obj => obj.Type == 25 && obj.Tile == new AuthoritativeCathedralPopulationPoint(x, y));
        Assert.Contains(map.Objects, obj => obj.Type == 85 && obj.Tile == new AuthoritativeCathedralPopulationPoint(35, 36));
        Assert.NotEqual(map.Geometry.NativePieceLayer, map.Project([], 6).NativePieceLayer);
        VerifySinglePlayerBetrayerJourney(content);
    }

    internal static void WriteLairInputs(string profile)
    {
        var root = Path.Combine(profile, AuthoritativeSetLevelAssets.DirectoryName);
        var rule = NativeSetLevelRule.Betrayer;
        const int size = 40, cells = size * size, fine = size * 2;
        foreach (var (name, tile) in new[] { (rule.Map, 1), (rule.Replacement!, 2) }) {
            var bytes = new byte[2 * (2 + cells * 17)];
            Put(0, size);
            Put(1, size);
            for (var index = 0; index < cells; index++) Put(2 + index, tile);
            if (name == rule.Map) {
                Place(26, 45, 25);
                Place(45, 46, 25);
                Place(26, 46, 85);
                Place(45, 47, 85);
                Place(35, 36, 85);
            }
            File.WriteAllBytes(Path.Combine(root, name), bytes);
            void Put(int index, int value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(index * 2), (ushort)value);
            void Place(int x, int y, int id) => Put(2 + 9 * cells + (y - 16) * fine + x - 16,
                Array.IndexOf(AuthoritativeHellPopulationLayout.ObjTypeConv, id));
        }
        File.WriteAllText(Path.Combine(root, NativeBetrayerTiming.FileName),
            $"movie_ticks\tgreeting_ticks\r\n{Timing.MovieTicks}\t{Timing.GreetingTicks}\r\n");
    }

    private static ComposedContent Content(NativeCampaignCatacombsTests.FloorAssetFixture owner, bool betrayer = true)
    {
        var ordinary = NativeCampaignCavesTests.FullCampaignProfile(owner, Seed, betrayer);
        return ComposedContent.Compose(BuiltInAuthoritativeGameHostAdapters.LoadCampaignContent(ordinary,
            Path.Combine(owner.ProfileDirectory, AuthoritativeCathedralQuestPieces.SidecarDirectory),
            Devilution.Server.Host.AuthoritativeQuestMode.Full, null)!);
    }

    private sealed class Campaign
    {
        private readonly DiabloGameMode gameMode;
        private readonly NativeQuestMode questMode;
        private readonly ComposedContent content;
        private AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime;
        private ulong tick = 1;
        internal DiabloSimulation Simulation { get; private set; }
        internal DiabloWorldState World => Simulation.WorldState;
        internal AuthoritativePlayerState Player => runtime.Read(Hero, player => player);
        internal AuthoritativeQuestState Quest => World.Quests[QuestId];

        internal Campaign(ComposedContent content, NativeQuestMode mode = NativeQuestMode.Full)
        {
            this.content = content;
            questMode = mode;
            gameMode = mode == NativeQuestMode.Multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer;
            var activation = Activate(content);
            Simulation = activation.Simulation;
            World.EnableNativeAudio();
            var fixture = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(
                HellMetadataTestFixture.RepositoryRoot(), "tools/native-test-heroes/warrior-l16.json")));
            runtime = Simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate(Hero, 0, null, null, null,
                startingLevelId: 0, startingPositionX: 24, startingPositionY: 31, testStart: fixture.ToTestStart(Simulation.Items!, activation)));
            runtime.Write(Hero, player => player.EntityId = 0x7000_0001);
            World.RestoreNativeHeroTownWarpUnlocks(fixture.TownWarpUnlocks);
        }

        private DiabloContentActivation Activate(ComposedContent source)
            => new DiabloContentBootstrap(DiabloSimulationFactory.Instance, AuthoritativeQuestPoolSelectionOrder.LegacyQuestIdSortedV1)
                .ActivateNativeTownClass(source, 0, Seed, gameMode, questMode);

        internal void EnterHell()
        {
            Enter(13);
            Enter(14);
            Enter(15);
        }

        internal AuthoritativeWarpTarget Warp(uint from, uint to)
            => Assert.Single(World.World!.WarpTargets, value => value.SourceLevelId == from && value.TargetLevelId == to);

        internal void Enter(uint level)
        {
            var route = Warp(Player.LevelId, level);
            var result = Trigger(route);
            Assert.True(result.Succeeded, $"L{route.SourceLevelId}->L{level}: {result.Failure}");
            Advance(12);
        }

        internal DiabloWorldIntentResult Trigger(AuthoritativeWarpTarget route)
        {
            Place(route.TriggerX, route.TriggerY);
            return AuthoritativeCavesRoutingTests.Commands(Simulation).ExecuteLevelTrigger(Player, ++tick, [Player]);
        }

        internal void Place(int x, int y)
        {
            Player.PositionX = x;
            Player.PositionY = y;
            Player.CurrentAction = null;
            Player.NativeWalkPath = null;
            Player.CombatMode = DiabloPlayerCombatMode.Stand;
            Player.CombatModeEndTick = 0;
        }

        internal void StandBy(int x, int y)
        {
            var cell = DeterministicGridCrawl.FindClosestValidPosition(x, y, 1, 1, (tx, ty) =>
                World.IsWalkable(Player.LevelId, tx, ty) && !World.IsOccupied(Player.LevelId, tx, ty, [Player], Player.EntityId));
            Assert.NotNull(cell);
            Place(cell.Value.X, cell.Value.Y);
        }

        /** The history a dropped unique leaves behind (items.cpp UniqueItemFlags), without rolling for one. */
        internal void RememberUniqueDrop(int unique)
        {
            const System.Reflection.BindingFlags field = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var items = typeof(DiabloWorldState).GetField("cathedralItems", field)!.GetValue(World)!;
            var flags = (HashSet<int>)items.GetType().GetField("uniqueItemFlags", field)!.GetValue(items)!;
            Assert.True(flags.Add(unique));
        }

        internal void Advance(ulong ticks) => runtime.AdvanceTo(tick += ticks);
        internal DiabloWorldIntentResult Execute(DiabloWorldIntent intent) => Simulation.Execute(Player, intent, ++tick, [Player]);

        /** missiles.cpp AddTownPortal: reads a Town Portal scroll two tiles east and returns the owned portal it opens. */
        internal AuthoritativePortal CastTownPortal()
        {
            var spell = Assert.Single(Simulation.Spells.Definitions, value => value.ProjectileBehavior == AuthoritativeProjectileBehavior.TownPortal);
            var scroll = Simulation.Items!.Definitions.First(value => value.SpellId == (int)spell.SpellId && value.MiscId == 21);
            var state = Simulation.Items.Generate(scroll.ItemId, 7) with { StatFlag = true };
            var slot = InventoryGridLayout.FindFirstPlacement(Player.InventoryGrid, state.InventoryWidth, state.InventoryHeight);
            Assert.True(slot >= 0);
            var index = Player.Inventory.Count;
            Player.Inventory.Add(new(0, 0, 7, 0, 0, state));
            InventoryGridLayout.Fill(Player.InventoryGrid, slot, index, state.InventoryWidth, state.InventoryHeight);
            var cast = Simulation.Execute(Player, new DiabloCastIntent(spell.SpellId, 0, Player.PositionX + 2, Player.PositionY,
                DiabloCastSourceKind.ConsumableItem, new(DiabloPlayerItemLocation.Inventory, (uint)index, state.StableItemId)), ++tick, [Player]);
            Assert.True(cast.Succeeded, cast.Failure?.ToString());
            Advance(30);
            var portal = Assert.Single(World.Portals.Values);
            Assert.Equal((Player.EntityId, 0U), (portal.OwnerEntityId, portal.DestinationLevelId));
            return portal;
        }

        /** Replays the single-player journey's minimal steps up to the end of Lazarus's greeting (Variable1 6). */
        internal void ReachLairAfterGreeting()
        {
            var timing = World.NativeCampaign!.Betrayer!;
            EnterHell();
            var stand = Assert.Single(World.Objects.Values, obj => obj.LevelId == 15 && obj.NativeObjectId == StaffStand);
            StandBy(stand.PositionX, stand.PositionY);
            Assert.True(Execute(new DiabloOperateObjectIntent(stand.EntityId)).Succeeded);
            Advance(30);
            var staff = Assert.Single(World.WorldItems.Values, item => item.State.ItemIndex == StaffIndex);
            StandBy(staff.PositionX, staff.PositionY);
            Assert.True(Execute(new DiabloPickupWorldItemIntent(staff.EntityId)).Succeeded);
            Enter(14);
            Enter(13);
            Enter(0);
            Assert.Equal(CainIntroduction, SpeakToCain().MessageId);
            EnterHell();
            Assert.True(Trigger(Warp(15, Lair)).Succeeded);
            Advance(12);
            foreach (var (x, y) in new[] { (26, 45), (45, 46) }) {
                var book = World.Objects.Values.Single(row => row.LevelId == Lair && (row.PositionX, row.PositionY) == (x, y));
                Place(x, y + 1);
                Assert.True(Execute(new DiabloOperateObjectIntent(book.EntityId)).Succeeded);
                Advance(12);
            }
            Place(35, 36);
            Advance(2);
            Advance((uint)timing.MovieTicks);
            Advance((uint)timing.GreetingTicks + 1);
            Assert.Equal(6, Quest.Variable1);
            Assert.Equal(0, Actor(Lazarus).DialogueMessageId);
        }

        internal DiabloGameplayEvent SpeakToCain()
        {
            var cain = World.NativeTownCatalog!.Roster.Residents.Single(value => value.TownerId == 4);
            StandBy(cain.PositionX, cain.PositionY);
            return Assert.Single(Execute(new DiabloTalkToTownerIntent(4)).Events);
        }

        internal AuthoritativeCombatTarget Actor(int unique)
            => Assert.Single(World.CombatTargets.Values, value => World.IsNativeBetrayerActor(value)
                && value.NativeInitialization!.Binding.NativeUniqueId == unique);

        internal void Defeat(int unique)
        {
            var actor = Actor(unique);
            actor.RestoreHitPointsQ6(64, actor.MaxHitPointsQ6);
            for (var swing = 0; swing < 20 && actor.HitPointsQ6 > 0; swing++) {
                Player.Life = Player.LifeMaximum;
                StandBy(actor.FuturePositionX, actor.FuturePositionY);
                _ = Simulation.Execute(Player, new DiabloAttackIntent(actor.EntityId), ++tick, [Player]);
                Advance(18);
            }
            Assert.Equal(0, actor.HitPointsQ6);
            Advance(32);
            Assert.Contains(actor.EntityId, World.Corpses.Keys);
        }

        internal void VerifyReplayRetainsTheLiveCheckpoint()
        {
            runtime.AdvanceTo(tick);
            var saved = new DiabloCohortCodec().Serialize(Simulation.CaptureCohortState(runtime));
            var activation = Activate(content);
            var executor = new StoreSimulationExecutor(activation,
                activation.PlayerLoadouts.CreateTemplate(Hero, 0, null, null, null,
                    startingLevelId: 0, startingPositionX: 24, startingPositionY: 31));
            var checkpoint = new AuthoritativeModuleCohortState(executor.CohortModuleId, executor.CohortFormatVersion, tick,
                [new(Hero, Player.EntityId)], saved);
            using var prepared = executor.PrepareCohortRestoreForReplay(checkpoint, HostCommandLog.CurrentReplayVersion);
            executor.CommitCohortRestore(prepared);
            Assert.Equal(saved, executor.CaptureCohortStateForReplay(saved).SerializedState);
        }

        internal void Resume(bool expectLairResync = false) => ResumeFrom(content, expectLairResync);

        internal void ResumeFrom(ComposedContent source, bool expectLairResync = false)
        {
            runtime.AdvanceTo(tick);
            var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(Simulation.CaptureSnapshot(Player, tick), spells: Simulation.Spells,
                items: Simulation.Items, levelGeometry: World.CapturePresentationLevelGeometry(), warpTargets: World.World!.WarpTargets);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            var codec = new DiabloCohortCodec();
            var before = Simulation.CaptureCohortState(runtime);
            var restored = Activate(source).CohortCandidateFactory!(codec.Deserialize(codec.Serialize(before)));
            runtime = restored.CreateRuntime();
            Simulation = restored.Simulation;
            World.EnableNativeAudio();
            var after = Simulation.CaptureCohortState(runtime);
            if (expectLairResync) {
                // Only ResyncQuests' effective lair geometry may differ from the live checkpoint.
                var projection = after.WorldInfrastructure.EffectiveLevels!.Single(level => level.LevelId == Lair);
                before = before with {
                    WorldInfrastructure = before.WorldInfrastructure with {
                        EffectiveLevels = ReplaceLair(before.WorldInfrastructure.EffectiveLevels!, projection),
                    },
                    CathedralDoors = before.CathedralDoors! with {
                        EffectiveLevels = ReplaceLair(before.CathedralDoors!.EffectiveLevels, projection),
                    },
                };
            }
            Assert.Equal(codec.Serialize(before), codec.Serialize(after));

            static DiabloWorldGeometryLevelState[] ReplaceLair(IReadOnlyList<DiabloWorldGeometryLevelState> levels,
                DiabloWorldGeometryLevelState replacement)
                => levels.Select(level => level.LevelId == Lair ? replacement : level).ToArray();
        }
    }
}
