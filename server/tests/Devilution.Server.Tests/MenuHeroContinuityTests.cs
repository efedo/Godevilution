using System.Net.Sockets;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Simulation;
using Devilution.Server.Stores;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class MenuHeroContinuityTests : IDisposable
{
    private const string IdentityHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Schema = ProtocolSchemaVersions.Legacy;
    private const int TickRate = 20;
    private readonly string root = Directory.CreateTempSubdirectory("menu-hero-continuity-").FullName;
    private readonly Dictionary<AuthoritativeTcpServer, ManualClockTimeProvider> clocks = [];

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task LocalGuestRejoiningAnEarlierGameImportsTheNewestArchiveAndCanLeaveAgain()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var archives = Path.Combine(root, "shared-heroes");
        var hero = new LocalHeroRoster(root).Create("Visitor", 0, GameMode.Multiplayer);
        var commonToken = hero.TokenForLocalMultiplayer(new string('b', 64));
        await using var gameA = Start("local-a", Multiplayer(stashGold: 9), archives);
        await using var gameB = Start("local-b", Multiplayer(), archives);
        var optionsA = Join(gameA, hero) with { ResumeToken = commonToken };
        var optionsB = Join(gameB, hero) with { ResumeToken = commonToken };

        PlayerSnapshot first;
        await using (var clientA = new AuthoritativeClient(optionsA)) {
            await clientA.ConnectAsync(token);
            first = await SpendPoint(gameA, clientA, token);
            Assert.True((await clientA.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, token)).Accepted);
        }

        PlayerSnapshot newest;
        await using (var clientB = new AuthoritativeClient(optionsB)) {
            await clientB.ConnectAsync(token);
            Assert.Equal(first.Attributes, (await SnapshotWhen(clientB, _ => true, token)).Players[0].Attributes);
            newest = await SpendPoint(gameB, clientB, token);
            Assert.True((await clientB.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, token)).Accepted);
        }

        await using var returning = new AuthoritativeClient(optionsA);
        await returning.ConnectAsync(token);
        var restored = (await SnapshotWhen(returning, _ => true, token)).Players[0];
        Assert.Equal(first.EntityId, restored.EntityId);
        Assert.Equal(newest.Attributes, restored.Attributes);
        Assert.Equal(newest.StatPoints, restored.StatPoints);
        Assert.Equal(9U, restored.StashGold);
        var leave = await returning.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, token);
        Assert.True(leave.Accepted, leave.Detail);
    }

    [Fact]
    public async Task DedicatedMultiplayerExitCarriesBothRosterHeroesAndStashesToAnotherHost()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var group = GroupFor(key);
        var roster = new LocalHeroRoster(root);
        var owner = roster.Create("Owner", 0, GameMode.Multiplayer);
        var guest = roster.Create("Guest", 0, GameMode.Multiplayer);
        await using var first = Start("dedicated-a", Multiplayer(stashGold: 37), signingKey: key);
        await using var second = Start("dedicated-b", Multiplayer(), signingKey: key);
        var saved = new List<(LocalMenuHero Hero, PlayerSnapshot Player)>();
        foreach (var hero in new[] { owner, guest }) {
            using var lease = roster.Lease(hero);
            await using var client = new AuthoritativeClient(Join(first, hero));
            await client.ConnectAsync(token);
            Assert.True(client.CanHandOffMultiplayerHero);
            var player = await SpendPoint(first, client, token);
            Assert.Null(await roster.LeaveWithHandoffAsync(hero, client, token));
            var export = ReadExport(roster, hero, key);
            Assert.Equal(1UL, export.Revision);
            if (hero == owner) {
                // The previous signed format includes the owner's proof in the envelope only.
                var legacy = export with {
                    Hero = export.Hero with { OwnerKeyId = null, HandoffAncestors = null, HandoffEarlierAncestors = null },
                };
                var path = Path.Combine(LocalMultiplayerHeroCheckpoint.DirectoryFor(root), $"{hero.Id:N}.{group}.handoff");
                File.WriteAllBytes(path, legacy.Seal(key).ToByteArray());
            }
            saved.Add((hero, player));
        }

        foreach (var (hero, prior) in saved) {
            using var lease = roster.Lease(hero);
            var options = Join(second, hero, roster);
            Assert.NotEqual(Join(first, hero).ResumeToken, options.ResumeToken);
            var export = roster.ReadHandoff(hero, group).ToByteArray();
            var tampered = export.ToArray();
            tampered[0] ^= 1;
            var path = Path.Combine(LocalMultiplayerHeroCheckpoint.DirectoryFor(root), $"{hero.Id:N}.{group}.handoff");
            File.WriteAllBytes(path, tampered);
            try {
                await using var refused = new AuthoritativeClient(options);
                await Assert.ThrowsAsync<InvalidDataException>(() => refused.ConnectAsync(token));
            } finally {
                File.WriteAllBytes(path, export);
            }

            await using var client = new AuthoritativeClient(options);
            await client.ConnectAsync(token);
            var player = (await SnapshotWhen(client, _ => true, token)).Players[0];
            Assert.Equal(hero.Name, player.CharacterName);
            Assert.Equal(prior.Attributes, player.Attributes);
            Assert.Equal(prior.StatPoints, player.StatPoints);
            Assert.Equal(37U, player.StashGold);
            Assert.Equal(71U, Assert.Single(player.Stash).Item.ItemSeed);
            await roster.LeaveWithHandoffAsync(hero, client, token);
            Assert.Equal(2UL, ReadExport(roster, hero, key).Revision);
        }
    }

    [Fact]
    public async Task ReplayingAPackedGuestJoinReproducesTheCheckpointBytes()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var guest = roster.Create("Traveller", 0, GameMode.Multiplayer);
        await using (var source = Start("replay-source", Multiplayer(stashGold: 37), signingKey: key)) {
            await using var visitor = new AuthoritativeClient(Join(source, guest));
            await visitor.ConnectAsync(token);
            Assert.Equal(37U, (await SnapshotWhen(visitor, _ => true, token)).Players[0].StashGold);
            await roster.LeaveWithHandoffAsync(guest, visitor, token);
        }

        var run = Path.Combine(root, "replay");
        using (var log = new HostCommandLog(run, [], 1))
        await using (var destination = Start("replay-target", Multiplayer(), signingKey: key, log: log,
            time: new ManualClockTimeProvider())) {
            var owner = roster.Create("Resident", 0, GameMode.Multiplayer);
            await using var resident = new AuthoritativeClient(Join(destination, owner));
            await resident.ConnectAsync(token);
            await SnapshotWhen(resident, _ => true, token);
            await using var imported = new AuthoritativeClient(Join(destination, guest, roster));
            await imported.ConnectAsync(token);
            Assert.Equal(37U, (await SnapshotWhen(imported, _ => true, token)).Players[0].StashGold);
        }

        var replayModule = Multiplayer();
        var replay = AuthoritativeCommandLogReplay.Run(run, null, null, replayModule, replayModule,
            new AuthoritativeCommandServer(replayModule));
        Assert.True(replay.Matches, replay.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LegacyAndCapablePeersBothAdmitTheSameSinglePlayerHero(bool clockGated)
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var module = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0, startingLife: 128);
        await using var host = Start("native-name", module, multiplayer: false, clockGated: clockGated);

        using var peer = new TcpClient();
        await peer.ConnectAsync("127.0.0.1", host.Port, token);
        var stream = peer.GetStream();
        await EnvelopeCodec.WriteAsync(stream, new Envelope { ClientHello = new ClientHello {
            ClientBuildId = "before-native-names", ProtocolSchemaVersion = Schema, ContentManifestHash = IdentityHash,
            RequestedCharacterName = "Sir Bob", SupportsClockGatedCommands = clockGated,
        } }, token);
        var hello = (await EnvelopeCodec.ReadAsync(stream, token))!.ServerHello;
        var initial = (await EnvelopeCodec.ReadAsync(stream, token))!.Snapshot;
        AssertLegacyName(initial);

        await EnvelopeCodec.WriteAsync(stream, new Envelope { SnapshotRequest = new() }, token);
        var next = (await EnvelopeCodec.ReadAsync(stream, token))!.Snapshot;
        AssertLegacyName(next);

        await using var modern = new AuthoritativeClient(Options(host) with { ResumeToken = hello.SessionToken });
        await modern.ConnectAsync(token);
        var admitted = await SnapshotWhen(modern, _ => true, token);
        Assert.Equal("Sir Bob", admitted.Players[0].CharacterName);
        Assert.Equal(initial.Players[0].EntityId, admitted.Players[0].EntityId);

        static void AssertLegacyName(Snapshot snapshot)
        {
            var name = Assert.Single(snapshot.Players).CharacterName;
            Assert.True(name.Length <= 31 && name.All(c => c is >= '!' and <= '~'),
                $"The legacy snapshot name validator rejects '{name}'.");
        }
    }

    private AuthoritativeTcpServer Start(string directory, StoreSimulationExecutor module, string? archives = null,
        byte[]? signingKey = null, HostCommandLog? log = null, bool multiplayer = true, bool clockGated = true,
        ManualClockTimeProvider? time = null, string? owner = null, string? slot = null)
    {
        var store = new AuthoritativeCohortStore(Path.Combine(root, directory));
        AuthoritativeTcpServer.ValidateCohortRootForStartup(store);
        _ = store.CreateWorldSeedStore().LoadOrCreate(1);
        var identity = new ProtocolServerIdentity("menu-hero-continuity", Schema, IdentityHash, TickRate) {
            GameMode = multiplayer ? AuthoritativeGameMode.Multiplayer : AuthoritativeGameMode.SinglePlayer,
        };
        time ??= new ManualClockTimeProvider();
        var clock = new RealtimeAuthoritativeClock(TickRate, time);
        var server = new AuthoritativeTcpServer(new AuthoritativeCommandServer(module) { CommandLog = log },
            new ProtocolHandshake(identity), clock, module, port: 0) {
            CohortStore = store, UseClockGatedCommandScheduling = clockGated, CommandLog = log,
            MultiplayerMenuHeroesDirectory = archives, MultiplayerHeroSigningKey = signingKey,
            MenuOwnerToken = owner, MenuSavePath = slot,
        };
        server.Start();
        clocks.Add(server, time);
        return server;
    }

    private static StoreSimulationExecutor Multiplayer(uint stashGold = 0)
        => new(new StoreCatalog(), startingGold: 100, startingLife: 128, startingStatPoints: 3,
            startingStashGold: stashGold, gameMode: DiabloGameMode.Multiplayer,
            startingStash: stashGold == 0 ? null : [new StashStoreItem(0, 0, 0, 0, 71, 0, 0,
                AuthoritativeItemState.Empty with { ItemType = 1, InventoryHeight = 1, InventoryWidth = 1 })]);

    private static ClientConnectionOptions Options(AuthoritativeTcpServer server)
        => new("127.0.0.1", server.Port, "continuity-client", Schema, IdentityHash) {
            SnapshotPollInterval = TimeSpan.FromMilliseconds(30),
        };

    private ClientConnectionOptions Join(AuthoritativeTcpServer server, LocalMenuHero hero, LocalHeroRoster? roster = null)
        => LocalMenuHost.JoinOptions(Options(server), hero, "127.0.0.1", server.Port, "", null, roster ?? new LocalHeroRoster(root));

    private static string GroupFor(byte[] key) => MultiplayerHeroTransport.GroupId(key);

    private static MultiplayerHeroHandoff ReadExport(LocalHeroRoster roster, LocalMenuHero hero, byte[] key)
    {
        var group = GroupFor(key);
        return MultiplayerHeroHandoff.Open(roster.ReadHandoff(hero, group), key, group,
            MultiplayerHeroTransport.RosterKeyId(hero.PrivateToken));
    }

    private static CancellationTokenSource Deadline()
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        return deadline;
    }

    private async Task<PlayerSnapshot> SpendPoint(AuthoritativeTcpServer host, AuthoritativeClient client,
        CancellationToken token, PlayerAttribute attribute = PlayerAttribute.Strength)
    {
        var first = await SnapshotWhen(client, _ => true, token);
        var before = first.Players[0].StatPoints;
        client.Queue(new Command { AllocateAttributeRequested = new() {
            Attribute = attribute, Amount = 1,
        } }, first.Tick + 1);
        await client.PollAsync(token);
        while (host.PendingCommandCount == 0)
            await Task.Delay(10, token);
        clocks[host].AdvanceMilliseconds(1000 / TickRate);
        var after = await SnapshotWhen(client, snapshot => snapshot.Players[0].StatPoints == before - 1, token);
        return after.Players[0];
    }

    private static async Task<Snapshot> SnapshotWhen(AuthoritativeClient client, Func<Snapshot, bool> predicate, CancellationToken token)
    {
        while (true) {
            foreach (var message in client.DrainMessages())
                if (message.Snapshot is { } state && predicate(state))
                    return state;
            await Task.Delay(10, token);
            await client.PollAsync(token);
        }
    }
}
