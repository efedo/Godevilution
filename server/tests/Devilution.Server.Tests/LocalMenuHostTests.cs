using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Server.Commands;
using Devilution.Server.Protocol;
using Devilution.Server.Simulation;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Xunit;

namespace Devilution.Server.Tests;

/** Production host binaries and the same launch recipe and transport as the Godot menu. */
public sealed class LocalMenuHostTests
{
    [Fact]
    [Trait("Category", "Slow")]
    public async Task SaveRequiresPauseAndLoadsTheSavedWorldOrStartsFreshWithTheSavedHero()
    {
        var root = Directory.CreateTempSubdirectory("c2-host-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(55));
        var token = timeout.Token;
        try {
            var roster = new LocalHeroRoster(root);
            var hero = roster.Create("Sir Bob", 1, GameMode.SinglePlayer);
            using var lease = roster.Lease(hero);
            var save = roster.SavePath(hero);
            var recipe = Recipe(root);
            var defaults = Defaults();
            const GameDifficulty difficulty = GameDifficulty.Nightmare;
            string savedItem;
            ulong savedTick;
            (int X, int Y) initialPosition, savedPosition;
            await using (var host = await LocalMenuHost.StartAsync(recipe, defaults, hero, save, LocalGameStart.New,
                difficulty, "", "", root, token)) {
                await using var client = new AuthoritativeClient(host.Connection);
                await client.ConnectAsync(token);
                Assert.True(client.CanPauseSession);
                Assert.True(client.CanSaveGame);
                var first = await PollSnapshot(client, _ => true, token);
                Assert.Equal(difficulty, first.Difficulty);
                Assert.Equal(hero.Name, first.Players[0].CharacterName);
                savedItem = first.Players[0].Equipment.First(item => item.State is not null).State!.ToString();
                initialPosition = (first.Players[0].PositionX, first.Players[0].PositionY);
                var queued = client.QueueRealtime(new Command { MoveRequested = new MoveRequested { DirectionY = 1 } }, first.Tick);
                var immediatePause = await client.RequestSessionMenuAsync(SessionMenuOperation.Pause, token);
                Assert.True(immediatePause.Accepted);
                Assert.True(immediatePause.Paused);
                Assert.Equal(0, client.PendingCommandCount);
                var queuedReceipt = Assert.Single(client.DrainMessages()
                    .SelectMany(message => message.Acknowledgement?.Results.AsEnumerable() ?? [])
                    .Where(result => result.ClientSequence == queued));
                Assert.Contains(queuedReceipt.Status, new[] { CommandStatus.Accepted, CommandStatus.Rescheduled });
                Assert.True(queuedReceipt.AppliedTick <= immediatePause.EffectiveTick);
                Assert.True((await client.RequestSessionMenuAsync(SessionMenuOperation.Resume, token)).Accepted);
                var moved = await PollSnapshot(client, snap => snap.Players[0].PositionY == initialPosition.Y + 1
                    && snap.Players[0].CombatMode == PlayerCombatMode.Stand, token);
                savedPosition = (moved.Players[0].PositionX, moved.Players[0].PositionY);
                File.WriteAllBytes(host.AutomapPath, [1, 3, 5]);

                Assert.False((await client.RequestSessionMenuAsync(SessionMenuOperation.SaveGame, token)).Accepted);
                var pause = await client.RequestSessionMenuAsync(SessionMenuOperation.Pause, token);
                Assert.True(pause.Accepted);
                Assert.True(pause.Paused);
                savedTick = pause.EffectiveTick;
                Assert.Equal(savedTick, (await PollSnapshot(client, s => s.Tick >= savedTick, token)).Tick);
                var written = await client.RequestSessionMenuAsync(SessionMenuOperation.SaveGame, token);
                Assert.True(written.Accepted, written.Detail);
                Assert.Equal(savedTick, written.EffectiveTick);
                Assert.True(roster.HasSave(hero));
                var saved = AuthoritativeMenuSave.Read(save);
                Assert.Equal(savedTick, saved.Document.Tick);
                Assert.Equal(AuthoritativeGameDifficulty.Nightmare, saved.Difficulty);
                using var otherWorld = new AuthoritativeCohortStore(Path.Combine(root, "other-world"));
                var originalEntries = Directory.GetFileSystemEntries(otherWorld.RootDirectory);
                Assert.Throws<InvalidDataException>(() => AuthoritativeMenuSave.Read(save, otherWorld,
                    AuthoritativeTcpServer.SessionIdForToken(Guid.NewGuid().ToString("N"))));
                Assert.Equal(originalEntries, Directory.GetFileSystemEntries(otherWorld.RootDirectory));
                var occupied = Path.Combine(otherWorld.RootDirectory, "existing-save");
                File.WriteAllText(occupied, "already in use");
                var error = Assert.Throws<InvalidDataException>(() => AuthoritativeMenuSave.Read(save, otherWorld));
                Assert.Contains("fresh live-world directory", error.Message);
                Assert.Equal("already in use", File.ReadAllText(occupied));
                Assert.False(File.Exists(otherWorld.CheckpointPath));
                Assert.False(File.Exists(Path.Combine(otherWorld.RootDirectory, AuthoritativeWorldSeedStore.FileName)));
                Assert.True((await client.RequestSessionMenuAsync(SessionMenuOperation.Resume, token)).Accepted);
                Assert.True((await PollSnapshot(client, s => s.Tick > savedTick, token)).Tick > savedTick);
            }

            await using (var restored = await LocalMenuHost.StartAsync(recipe, defaults, hero, save,
                LocalGameStart.Load, GameDifficulty.Normal, "", "", root, token)) {
                await using var client = new AuthoritativeClient(restored.Connection);
                await client.ConnectAsync(token);
                var loaded = await PollSnapshot(client, _ => true, token);
                Assert.Equal(difficulty, loaded.Difficulty);
                Assert.Equal(savedTick, loaded.Tick);
                Assert.Equal(hero.Name, loaded.Players[0].CharacterName);
                Assert.Equal(savedPosition, (loaded.Players[0].PositionX, loaded.Players[0].PositionY));
                Assert.Equal(new byte[] { 1, 3, 5 }, File.ReadAllBytes(restored.AutomapPath));
                Assert.Contains(loaded.Players[0].Equipment, item => item.State?.ToString() == savedItem);
            }

            await using (var fresh = await LocalMenuHost.StartAsync(recipe, defaults, hero, save,
                LocalGameStart.New, GameDifficulty.Hell, "", "", root, token)) {
                await using var client = new AuthoritativeClient(fresh.Connection);
                await client.ConnectAsync(token);
                var started = await PollSnapshot(client, _ => true, token);
                Assert.Equal(GameDifficulty.Hell, started.Difficulty);
                Assert.Equal(0u, started.Players[0].LevelId);
                Assert.Equal(initialPosition, (started.Players[0].PositionX, started.Players[0].PositionY));
                Assert.False(File.Exists(fresh.AutomapPath));
                Assert.Contains(started.Players[0].Equipment, item => item.State?.ToString() == savedItem);

                var resumeToken = client.SessionToken;
                await client.ReconnectAsync(token);
                var rejoined = await PollSnapshot(client, _ => true, token);
                Assert.Equal(resumeToken, client.SessionToken);
                Assert.Equal(GameDifficulty.Hell, rejoined.Difficulty);
                Assert.Equal(started.Players[0].EntityId, rejoined.Players[0].EntityId);
                Assert.Contains(rejoined.Players[0].Equipment, item => item.State?.ToString() == savedItem);
            }

            Assert.Equal(savedTick, AuthoritativeMenuSave.Read(save).Document.Tick);
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MultiplayerCreationAdvertisesAndEnforcesPasswordWithoutPausingAuthority()
    {
        var root = Directory.CreateTempSubdirectory("c2-multi-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var token = timeout.Token;
        try {
            var hero = new LocalHeroRoster(root).Create("JoinHero", 0, GameMode.Multiplayer);
            await using (var host = await LocalMenuHost.StartAsync(Recipe(root), Defaults(), hero, null, LocalGameStart.New,
                GameDifficulty.Normal, "Test Game", "password", root, token)) {
                var listed = Assert.Single(LocalMenuHost.Browse(root, host.Connection.ContentManifestHash));
                Assert.Equal(host.Connection.Port, listed.Port);
                Assert.Equal("Test Game", listed.Name);
                Assert.True(listed.Private);
                await using (var rejected = new AuthoritativeClient(host.Connection with { GamePassword = "wrong" }))
                    await Assert.ThrowsAsync<InvalidDataException>(() => rejected.ConnectAsync(token));

                await using var joined = new AuthoritativeClient(host.Connection);
                await joined.ConnectAsync(token);
                Assert.Equal(GameMode.Multiplayer, joined.ServerGameMode);
                Assert.False(joined.CanPauseSession);
                Assert.False(joined.CanSaveGame);
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => joined.RequestSessionMenuAsync(SessionMenuOperation.Pause, token));
                var first = await PollSnapshot(joined, _ => true, token);
                Assert.True((await PollSnapshot(joined, later => later.Tick > first.Tick, token)).Tick > first.Tick);
            }
            Assert.Empty(Directory.EnumerateFiles(root, "*.json").Where(path =>
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _)));
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AuthenticatedMenuOwnerSavesAndResumesWithASecondSocketStillWaitingForHello()
    {
        var root = Directory.CreateTempSubdirectory("c2-save-unverified-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        try {
            var adapter = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0, startingLife: 128);
            using var store = new AuthoritativeCohortStore(Path.Combine(root, "world"));
            AuthoritativeTcpServer.ValidateCohortRootForStartup(store);
            _ = store.CreateWorldSeedStore().LoadOrCreate(1);
            const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var owner = Guid.NewGuid().ToString("N");
            var save = Path.Combine(root, "hero.zip");
            var identity = new ProtocolServerIdentity("menu-owner-test", "0.1.0", hash, 20);
            var time = new ManualClockTimeProvider();
            await using var host = new AuthoritativeTcpServer(new AuthoritativeCommandServer(adapter),
                new ProtocolHandshake(identity), new RealtimeAuthoritativeClock(20, time), adapter, port: 0) {
                CohortStore = store, UseClockGatedCommandScheduling = true,
                MenuOwnerToken = owner, MenuSavePath = save,
            };
            host.Start();
            using var peer = new TcpClient();
            await peer.ConnectAsync(IPAddress.Loopback, host.Port, token);
            await using var stream = peer.GetStream();
            await EnvelopeCodec.WriteAsync(stream, new Envelope { ClientHello = new ClientHello {
                ClientBuildId = "menu-owner", ProtocolSchemaVersion = "0.1.0", ContentManifestHash = hash,
                SupportsClockGatedCommands = true, SupportsSessionMenu = true, SupportsPersistentSessionMenu = true,
                ResumeToken = owner,
            } }, token);
            Assert.True((await EnvelopeCodec.ReadAsync(stream, token))!.ServerHello.SupportsSaveGame);
            Assert.NotNull((await EnvelopeCodec.ReadAsync(stream, token))!.Snapshot);
            Assert.True((await Request(SessionMenuOperation.Pause, 1)).Paused);
            using var unverified = new TcpClient();
            await unverified.ConnectAsync(IPAddress.Loopback, host.Port, token);
            while (host.OpenTransportCount != 2) await Task.Delay(10, token);

            var written = await Request(SessionMenuOperation.SaveGame, 2);
            Assert.True(written.Accepted, written.Detail);
            Assert.True(written.Paused);
            Assert.Equal(written.EffectiveTick, AuthoritativeMenuSave.Read(save).Document.Tick);
            var resumed = await Request(SessionMenuOperation.Resume, 3);
            Assert.True(resumed.Accepted, resumed.Detail);
            Assert.False(resumed.Paused);

            async Task<SessionMenuAck> Request(SessionMenuOperation operation, ulong id)
            {
                await EnvelopeCodec.WriteAsync(stream, new Envelope {
                    SessionMenuRequest = new() { Operation = operation, RequestId = id },
                }, token);
                return (await EnvelopeCodec.ReadAsync(stream, token))!.SessionMenuAck;
            }
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHeldClockStartsWithTheFirstAdmission(bool hold)
    {
        var root = Directory.CreateTempSubdirectory("held-clock-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        try {
            var adapter = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0, startingLife: 128);
            using var store = new AuthoritativeCohortStore(Path.Combine(root, "world"));
            AuthoritativeTcpServer.ValidateCohortRootForStartup(store);
            _ = store.CreateWorldSeedStore().LoadOrCreate(1);
            const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var commands = new AuthoritativeCommandServer(adapter);
            await using var host = new AuthoritativeTcpServer(commands, new ProtocolHandshake(
                new ProtocolServerIdentity("held-clock-test", "0.1.0", hash, 20)),
                new RealtimeAuthoritativeClock(20, timeProvider: null, startPaused: hold), adapter, port: 0) {
                CohortStore = store, UseClockGatedCommandScheduling = true, HoldClockUntilJoin = hold,
            };
            host.Start();
            await Task.Delay(300, token);
            Assert.Equal(hold, commands.CurrentTick == 0);
            using var peer = new TcpClient();
            await peer.ConnectAsync(IPAddress.Loopback, host.Port, token);
            await using var stream = peer.GetStream();
            await EnvelopeCodec.WriteAsync(stream, new Envelope { ClientHello = new ClientHello {
                ClientBuildId = "held-clock", ProtocolSchemaVersion = "0.1.0", ContentManifestHash = hash,
                SupportsClockGatedCommands = true,
            } }, token);
            Assert.NotNull((await EnvelopeCodec.ReadAsync(stream, token))!.ServerHello);
            var first = (await EnvelopeCodec.ReadAsync(stream, token))!.Snapshot;
            Assert.Equal(hold, first.Tick == 0);
            while (commands.CurrentTick <= first.Tick) await Task.Delay(10, token);
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    [Trait("Category", "Slow")]
    public async Task RecreatingLocalMultiplayerKeepsBothHeroesAndStashesInAFreshWorld()
    {
        var root = Directory.CreateTempSubdirectory("c2-pack-two-heroes-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(55));
        var token = timeout.Token;
        try {
            var roster = new LocalHeroRoster(root);
            var owner = roster.Create("GameOwner", 0, GameMode.Multiplayer);
            var guest = roster.Create("GameGuest", 1, GameMode.Multiplayer);
            var recipe = Recipe(root);
            recipe = recipe with {
                Arguments = recipe.Arguments + " --starting-gold 100 --starting-stat-points 3" + StashBesideSpawn(root, recipe),
            };
            var defaults = Defaults();
            PlayerSnapshot ownerSaved;
            PlayerSnapshot guestSaved;
            string originalToken;
            await using (var host = await LocalMenuHost.StartAsync(recipe, defaults, owner, null,
                LocalGameStart.New, GameDifficulty.Normal, "First Game", "", root, token)) {
                originalToken = host.Connection.ResumeToken;
                var game = Assert.Single(LocalMenuHost.Browse(root, host.Connection.ContentManifestHash));
                await using var hostClient = new AuthoritativeClient(host.Connection);
                var guestOptions = LocalMenuHost.JoinOptions(host.Connection, guest, "localhost", game.Port, "", game, roster);
                await using var guestClient = new AuthoritativeClient(guestOptions);
                await hostClient.ConnectAsync(token);
                await guestClient.ConnectAsync(token);
                ownerSaved = await AdvanceHeroAndStash(hostClient, 1, 13, token);
                guestSaved = await AdvanceHeroAndStash(guestClient, 2, 27, token);

                // A second proved transport may overlap reconnect, but only the last can export.
                await using var reconnect = new AuthoritativeClient(guestOptions);
                await reconnect.ConnectAsync(token);
                Assert.False((await guestClient.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, token)).Accepted);
                await guestClient.DisconnectAsync();
                var before = await PollSnapshot(reconnect, _ => true, token);
                var statPoints = guestSaved.StatPoints;
                reconnect.QueueRealtime(new Command {
                    AllocateAttributeRequested = new() { Attribute = PlayerAttribute.Vitality, Amount = 1 },
                }, before.Tick);
                guestSaved = (await PollSnapshot(reconnect,
                    snapshot => snapshot.Players[0].StatPoints == statPoints - 1, token)).Players[0];
            }

            Assert.Empty(Directory.EnumerateDirectories(recipe.StorageDirectory, "live-*"));
            await using (var host = await LocalMenuHost.StartAsync(recipe, defaults, owner, null,
                LocalGameStart.New, GameDifficulty.Normal, "Second Game", "", root, token)) {
                var game = Assert.Single(LocalMenuHost.Browse(root, host.Connection.ContentManifestHash));
                await using var first = new AuthoritativeClient(host.Connection);
                await using var second = new AuthoritativeClient(
                    LocalMenuHost.JoinOptions(host.Connection, guest, "127.0.0.1", game.Port, "", game, roster));
                await first.ConnectAsync(token);
                await second.ConnectAsync(token);
                var ownerRestored = (await PollSnapshot(first, _ => true, token)).Players[0];
                var guestRestored = (await PollSnapshot(second, _ => true, token)).Players[0];
                CheckRestored(ownerSaved, ownerRestored);
                CheckRestored(guestSaved, guestRestored);
                Assert.Equal(originalToken, host.Connection.ResumeToken);
            }
        } finally {
            Directory.Delete(root, recursive: true);
        }

        static void CheckRestored(PlayerSnapshot saved, PlayerSnapshot actual)
        {
            Assert.Equal(saved.CharacterName, actual.CharacterName);
            Assert.Equal(saved.CharacterClassId, actual.CharacterClassId);
            Assert.Equal(saved.Attributes, actual.Attributes);
            Assert.Equal(saved.StatPoints, actual.StatPoints);
            Assert.Equal(saved.Gold, actual.Gold);
            Assert.Equal(saved.StashGold, actual.StashGold);
            Assert.Equal(saved.Stash.ToArray(), actual.Stash.ToArray());
            Assert.Equal(saved.Equipment.ToArray(), actual.Equipment.ToArray());
            Assert.False(actual.StashOpen);
            Assert.Equal(0U, actual.LevelId);
        }
    }

    [Fact]
    [Trait("Category", "Slow")]
    public async Task MultiplayerCreateUsesLevelFromThePackedHero()
    {
        var root = Directory.CreateTempSubdirectory("c2-level-create-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(50));
        var token = timeout.Token;
        try {
            var hero = new LocalHeroRoster(root).Create("Inventor", 0, GameMode.Multiplayer);
            var recipe = Recipe(root);
            string ownerToken;
            await using (var normal = await LocalMenuHost.StartAsync(recipe, Defaults(), hero, null,
                LocalGameStart.New, GameDifficulty.Normal, "Practice", "", root, token)) {
                ownerToken = normal.Connection.ResumeToken;
                await using var client = new AuthoritativeClient(normal.Connection);
                await client.ConnectAsync(token);
            }
            var savedPath = LocalMultiplayerHeroCheckpoint.PathForSession(
                LocalMultiplayerHeroCheckpoint.DirectoryFor(recipe.StorageDirectory), LocalMultiplayerHeroCheckpoint.Hash(ownerToken));
            var saved = Assert.IsType<LocalMultiplayerHeroCheckpoint>(LocalMultiplayerHeroCheckpoint.Read(savedPath));
            var progress = JsonNode.Parse(saved.PackedPlayer)!.AsObject();
            // Seed a real server archive at the native threshold without playing twenty levels.
            progress["CharacterLevel"] = 20;
            (saved with { Revision = Guid.NewGuid(), CharacterLevel = 20, PackedPlayer = progress.ToJsonString() })
                .Publish(savedPath, saved.Revision);

            Assert.True(recipe.Allows(GameDifficulty.Nightmare, GameMode.Multiplayer, recipe.GetHeroLevel(hero)));
            Assert.False(recipe.Allows(GameDifficulty.Hell, GameMode.Multiplayer, recipe.GetHeroLevel(hero)));
            await using var nightmare = await LocalMenuHost.StartAsync(recipe, Defaults(), hero, null,
                LocalGameStart.New, GameDifficulty.Nightmare, "Challenge", "", root, token);
            await using var resumed = new AuthoritativeClient(nightmare.Connection);
            await resumed.ConnectAsync(token);
            var snapshot = await PollSnapshot(resumed, _ => true, token);
            Assert.Equal(GameDifficulty.Nightmare, snapshot.Difficulty);
            Assert.Equal(20U, snapshot.Players[0].CharacterLevel);
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(DiabloDifficulty.Nightmare, 19U, false)]
    [InlineData(DiabloDifficulty.Nightmare, 20U, true)]
    [InlineData(DiabloDifficulty.Hell, 29U, false)]
    [InlineData(DiabloDifficulty.Hell, 30U, true)]
    public async Task MultiplayerJoinUsesTheServerOwnedHeroLevel(DiabloDifficulty difficulty, uint level, bool allowed)
    {
        var root = Directory.CreateTempSubdirectory("c2-level-join-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        try {
            var adapter = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0, startingLife: 128,
                startingCharacterLevel: level, gameMode: DiabloGameMode.Multiplayer, difficulty: difficulty);
            using var store = new AuthoritativeCohortStore(root);
            AuthoritativeTcpServer.ValidateCohortRootForStartup(store);
            _ = store.CreateWorldSeedStore().LoadOrCreate(1);
            const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var identity = new ProtocolServerIdentity("difficulty-test", "0.1.0", hash, 20) {
                GameMode = AuthoritativeGameMode.Multiplayer,
            };
            await using var host = new AuthoritativeTcpServer(new AuthoritativeCommandServer(adapter),
                new ProtocolHandshake(identity), new RealtimeAuthoritativeClock(20), adapter, port: 0) {
                CohortStore = store, UseClockGatedCommandScheduling = true,
            };
            host.Start();
            using var peer = new TcpClient();
            await peer.ConnectAsync(IPAddress.Loopback, host.Port, token);
            await using var stream = peer.GetStream();
            await EnvelopeCodec.WriteAsync(stream, new Envelope { ClientHello = new ClientHello {
                ClientBuildId = "difficulty-guest", ProtocolSchemaVersion = "0.1.0", ContentManifestHash = hash,
                SupportsClockGatedCommands = true, ExpectedGameMode = GameMode.Multiplayer,
            } }, token);
            var reply = await EnvelopeCodec.ReadAsync(stream, token);
            Assert.NotNull(reply);
            if (allowed) {
                Assert.Equal(Envelope.PayloadOneofCase.ServerHello, reply.PayloadCase);
                var snapshot = await EnvelopeCodec.ReadAsync(stream, token);
                Assert.Equal(level, Assert.Single(snapshot!.Snapshot.Players).CharacterLevel);
            } else {
                Assert.Equal(Envelope.PayloadOneofCase.Error, reply.PayloadCase);
                Assert.Contains(difficulty == DiabloDifficulty.Nightmare ? "level 20" : "level 30", reply.Error.Detail);
                Assert.Empty(host.ActiveSessionIds);
            }
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ReplayedMultiplayerJoinsRetainTheirRecordedLevel()
    {
        var adapter = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0, startingLife: 128,
            gameMode: DiabloGameMode.Multiplayer, difficulty: DiabloDifficulty.Hell);
        adapter.InitializeParticipant("recorded-hero", new AuthoritativeParticipantSelection(null) { EntityId = 1 });

        Assert.Equal("recorded-hero", Assert.Single(adapter.CaptureCohortState().Participants).SessionId);
    }

    private static async Task<PlayerSnapshot> AdvanceHeroAndStash(AuthoritativeClient client, uint points,
        uint gold, CancellationToken token)
    {
        var first = await PollSnapshot(client, _ => true, token);
        var hero = first.Players[0];
        var spent = await ApplyAsync(first, new Command {
            AllocateAttributeRequested = new() { Attribute = PlayerAttribute.Strength, Amount = points },
        }, state => state.StatPoints == hero.StatPoints - points);
        var opened = await ApplyAsync(spent, new Command { OpenStashRequested = new() }, state => state.StashOpen);
        var deposited = await ApplyAsync(opened, new Command { DepositStashGoldRequested = new() { Amount = gold } },
            state => state.StashGold == gold);
        var equipment = deposited.Players[0].Equipment.First(item => item.State is { StableItemId: > 0 });
        var moved = await ApplyAsync(deposited, new Command {
            MoveItemRequested = new() {
                Item = new() { Location = PlayerItemLocation.Equipment, Slot = equipment.Slot,
                    StableItemId = equipment.State.StableItemId },
                Destination = new() { Location = PlayerItemLocation.Stash, Slot = 0, Page = 0,
                    StableItemId = equipment.State.StableItemId },
            },
        }, state => state.Stash.Any(item => item.Item.ItemSeed == equipment.ItemSeed));
        return moved.Players[0];

        async Task<Snapshot> ApplyAsync(Snapshot before, Command command, Func<PlayerSnapshot, bool> applied)
        {
            var sequence = client.QueueRealtime(command, before.Tick);
            while (true) {
                await client.PollAsync(token);
                foreach (var message in client.DrainMessages()) {
                    if (message.Acknowledgement?.Results.FirstOrDefault(result => result.ClientSequence == sequence) is {
                            Status: CommandStatus.Rejected, RejectReason: not CommandRejectReason.TooLate,
                        } rejected) {
                        var at = before.Players[0];
                        Assert.Fail($"{command.IntentCase} was refused: {rejected.RejectReason}; at ({at.PositionX},{at.PositionY}).");
                    }
                    if (message.Snapshot is { } snapshot && snapshot.Tick > before.Tick && applied(snapshot.Players[0]))
                        return snapshot;
                }
                await Task.Delay(10, token);
            }
        }
    }

    private static string StashBesideSpawn(string root, LocalMenuHostRecipe recipe)
    {
        var overlay = Path.Combine(root, "stash-overlay");
        Directory.CreateDirectory(overlay);
        var baseManifest = File.ReadAllText(Path.Combine(recipe.WorkingDirectory, "server", "content", "base", "content-pack.json"));
        var schema = JsonNode.Parse(baseManifest)!["schema"]!.ToJsonString();
        File.WriteAllText(Path.Combine(overlay, "content-pack.json"), $$"""
            {
                "formatVersion": 1,
                "id": "test.nearby-stash",
                "version": "1",
                "dependencies": ["devilution.base"],
                "schema": {{schema}},
                "overlays": [{ "table": "towner_greetings.tsv", "keys": ["towner_id"], "mode": "upsert" }]
            }
            """);
        File.WriteAllText(Path.Combine(overlay, "towner_greetings.tsv"),
            "towner_id\tlevel_id\tlevel_symbol\tposition_x\tposition_y\tmessage_id\n7\t0\ttown\t1\t1\t179\n");
        return $" --content-overlay \"{overlay}\"";
    }

    private static async Task<Snapshot> PollSnapshot(AuthoritativeClient client, Func<Snapshot, bool> filter, CancellationToken token)
    {
        while (true) {
            await client.PollAsync(token);
            foreach (var message in client.DrainMessages())
                if (message.Snapshot is { } snapshot && filter(snapshot))
                    return snapshot;
            await Task.Delay(10, token);
        }
    }

    internal static ClientConnectionOptions Defaults()
        => new("127.0.0.1", 6113, "session-menu-test", ProtocolSchemaVersions.IndependentContentAndRulesetIdentity, "");

    internal static LocalMenuHostRecipe Recipe(string root)
    {
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "AGENTS.md"))) repository = repository.Parent;
        Assert.NotNull(repository);
        var config = typeof(LocalMenuHostTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var target = OperatingSystem.IsWindows() ? "Devilution.Server.exe" : "Devilution.Server";
        var executable = Path.Combine(repository.FullName, "server", "src", "Devilution.Server", "bin", config, "net10.0", target);
        Assert.True(File.Exists(executable), $"Server test executable missing at {executable}.");
        return new(executable, repository.FullName,
            "--protocol-version 0.2.0 --command-scheduling clock-gated --persistence-mode cohort --command-log false --tick-rate 20 --starting-level 0 --skip-floor-entry-warmup true",
            Path.Combine(root, "live"), SupportsHigherDifficulties: true, SupportsMultiplayer: true);
    }
}
