using System.Net;
using System.Net.Sockets;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class MenuHeroContinuityTests
{
    [Fact]
    public async Task HigherLegacyReceiptFromAnIgnoredEqualRevisionOfferKeepsBothBranches()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("LegacyTransfer", 0, GameMode.Multiplayer);
        await using var home = Start("legacy-home", Multiplayer(stashGold: 37), signingKey: key);
        var homeOptions = Join(home, hero, roster);
        await using (var first = new AuthoritativeClient(homeOptions)) {
            await first.ConnectAsync(token);
            Assert.Null(await roster.LeaveWithHandoffAsync(hero, first, token));
        }

        // Both games save from the same base. The legacy host keeps its own hero when offered an
        // equal revision and then advances that branch, so a higher counter does not prove descent.
        var (offered, expected) = await PlayPortableHeroAsync("legacy-offered", roster, hero, key, token);
        var (olderBase, _) = await PlayPortableHeroAsync("legacy-rival-base", roster, hero, key, token, PlayerAttribute.Strength);
        Assert.Equal(offered.Revision, olderBase.Revision);
        Assert.NotEqual(offered.Hero.PackedPlayer, olderBase.Hero.PackedPlayer);
        var path = HandoffFile(hero, key);
        File.WriteAllBytes(path, olderBase.Seal(key).ToByteArray());
        var (next, _) = await PlayPortableHeroAsync("legacy-rival-progress", roster, hero, key, token, PlayerAttribute.Dexterity);
        var legacy = (next with {
            Hero = next.Hero with { HandoffAncestors = null, HandoffEarlierAncestors = null, OwnerKeyId = null },
        }).Seal(key);
        var original = offered.Seal(key);
        File.WriteAllBytes(path, original.ToByteArray());

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serving = ServeLegacyExitAsync(listener, key, original, legacy, token);
        await using (var connected = new AuthoritativeClient(LocalMenuHost.JoinOptions(Options(home), hero,
            "127.0.0.1", port, "", null, roster))) {
            await connected.ConnectAsync(token);
            var warning = await roster.LeaveWithHandoffAsync(hero, connected, token);
            Assert.Equal(MultiplayerHeroHistory.ConflictMessage, warning);
        }
        await serving;
        Assert.Equal(original, roster.ReadHandoff(hero, GroupFor(key)));
        var conflict = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.conflict"));
        Assert.Equal(legacy.ToByteArray(), File.ReadAllBytes(conflict));

        // Older roster clients may still send the former observation field. The signed receipt must stand on its own.
        var oldAdmission = await SendProtectedHelloAsync(home, (offer, channel) => {
            var hello = new ClientHello {
                ClientBuildId = "legacy-lineage-client", ProtocolSchemaVersion = Schema, ContentManifestHash = IdentityHash,
                ResumeToken = homeOptions.ResumeToken, MultiplayerHeroId = hero.HandoffId(), MultiplayerHeroHandoff = legacy,
                SupportsClockGatedCommands = true, SupportsSessionMenu = true, SupportsPersistentSessionMenu = true,
            };
            hello.MultiplayerHeroObservedAncestors.Add(offered.Hero.History().ChildAncestors());
            MultiplayerHeroTransport.SignAdmission(offer, hello, hero.PrivateToken);
            return channel.ProtectClientHello(hello);
        }, token);
        Assert.Equal(MultiplayerHeroHistory.ConflictMessage, oldAdmission.Error?.Detail);

        await using var returned = new AuthoritativeClient(homeOptions);
        await returned.ConnectAsync(token);
        var restored = (await SnapshotWhen(returned, _ => true, token)).Players[0];
        Assert.Equal(expected.Attributes, restored.Attributes);
        Assert.Equal(expected.StatPoints, restored.StatPoints);
    }

    [Fact]
    public async Task HostRevisitedAfter257SequentialSavesUsesTheRetainedEarlierAncestor()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("LongTransfer", 0, GameMode.Multiplayer);
        await using var home = Start("long-home", Multiplayer(), signingKey: key);
        var homeOptions = Join(home, hero, roster);
        await using (var first = new AuthoritativeClient(homeOptions)) {
            await first.ConnectAsync(token);
            Assert.Null(await roster.LeaveWithHandoffAsync(hero, first, token));
        }
        var savedBase = ReadExport(roster, hero, key);
        var (next, progressed) = await PlayPortableHeroAsync("long-progress", roster, hero, key, token);
        var head = next.Hero;
        // Use the production save policy for every link without flushing hundreds of full game worlds.
        for (var revision = next.Revision + 1; revision <= savedBase.Revision + 257; revision++) {
            head = (head with { Revision = Guid.NewGuid(), HandoffRevision = revision }).WithParentHistory(head.History());
        }
        Assert.Equal(256, head.HandoffAncestors!.Count);
        Assert.DoesNotContain(savedBase.Hero.History().Head, head.HandoffAncestors);
        var changed = (next with { Hero = head, Revision = head.HandoffRevision }).Seal(key);
        File.WriteAllBytes(HandoffFile(hero, key), changed.ToByteArray());

        await using var returned = new AuthoritativeClient(homeOptions);
        await returned.ConnectAsync(token);
        var loaded = (await SnapshotWhen(returned, _ => true, token)).Players[0];
        Assert.Equal(progressed.Attributes, loaded.Attributes);
        Assert.Equal(progressed.StatPoints, loaded.StatPoints);
        Assert.Null(await roster.LeaveWithHandoffAsync(hero, returned, token));
        var exported = ReadExport(roster, hero, key);
        Assert.Contains(savedBase.Hero.History().Head, exported.Hero.History().Ancestors);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateGameRecoversTheOriginalCohortsInterruptedArchive(bool committed)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(55));
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("InterruptedSave", 0, GameMode.Multiplayer);
        var directory = LocalMultiplayerHeroCheckpoint.DirectoryFor(root);
        var resume = hero.TokenForLocalMultiplayer(LocalMultiplayerHeroCheckpoint.RealmFor(root));
        var path = LocalMultiplayerHeroCheckpoint.PathForSession(directory, LocalMultiplayerHeroCheckpoint.Hash(resume));
        var fault = new IOException("Interrupted during the Leave Game cohort publication.");
        Guid before;
        PlayerSnapshot progressed;
        var original = Path.Combine($"live-{Guid.NewGuid():N}", "save");
        var interrupted = Start(original, Multiplayer(stashGold: 37), directory, signingKey: key);
        try {
            var options = Join(interrupted, hero, roster) with { ResumeToken = resume };
            await using (var first = new AuthoritativeClient(options)) {
                await first.ConnectAsync(token);
                Assert.Null(await roster.LeaveWithHandoffAsync(hero, first, token));
            }
            before = LocalMultiplayerHeroCheckpoint.Read(path)!.Revision;
            await using var playing = new AuthoritativeClient(options);
            await playing.ConnectAsync(token);
            progressed = await SpendPoint(interrupted, playing, token);
            var interruptedPhase = committed ? AuthoritativePublicationPhase.AfterCanonicalRename
                : AuthoritativePublicationPhase.AfterFlushBeforeRename;
            interrupted.CohortStore!.PublicationObserver = (phase, _) => {
                if (phase == interruptedPhase) throw fault;
            };
            SessionMenuAck? reply = null;
            var disconnect = await Record.ExceptionAsync(async () =>
                reply = await playing.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, token));
            if (disconnect is not null)
                Assert.IsAssignableFrom<IOException>(disconnect);
            Assert.False(reply?.Accepted ?? false);
            Assert.Same(fault, await Record.ExceptionAsync(() => interrupted.Completion.WaitAsync(token)));
        } finally {
            var shutdown = await Record.ExceptionAsync(() => interrupted.DisposeAsync().AsTask());
            if (shutdown is not null) Assert.Same(fault, shutdown);
        }

        var stage = LocalMultiplayerHeroCheckpoint.Read(Assert.Single(Directory.GetFiles(directory, "*.pending")))!;
        // Direct admission still refuses a stage that starts after the launcher check.
        await using (var competing = Start("competing", Multiplayer(), directory, signingKey: key)) {
            await using var blocked = new AuthoritativeClient(Join(competing, hero, roster) with { ResumeToken = resume });
            var blockedJoin = await Assert.ThrowsAsync<InvalidDataException>(() => blocked.ConnectAsync(token));
            Assert.Contains("unfinished save", blockedJoin.Message);
            Assert.Empty(competing.ActiveSessionIds);
        }

        var originalCheckpoint = Path.Combine(root, original, AuthoritativeCohortStore.CheckpointFileName);
        var originalBytes = File.ReadAllBytes(originalCheckpoint);
        var recipe = LocalMenuHostTests.Recipe(root) with { StorageDirectory = root };
        Assert.True(recipe.HasInterruptedSave(hero));
        await using (var fresh = await LocalMenuHost.StartAsync(recipe, LocalMenuHostTests.Defaults(), hero,
            null, LocalGameStart.New, GameDifficulty.Normal, "Fresh game", "", root, token)) {
            Assert.Equal(resume, fresh.Connection.ResumeToken);
            Assert.False(recipe.HasInterruptedSave(hero));
            Assert.Equal(originalBytes, File.ReadAllBytes(originalCheckpoint));
        }
        var published = LocalMultiplayerHeroCheckpoint.Read(path)!;
        Assert.Equal(committed ? stage.Revision : before, published.Revision);

        await using var recovered = Start(original, Multiplayer(), directory, signingKey: key);
        Assert.Empty(Directory.GetFiles(directory, "*.pending"));
        await using var resumed = new AuthoritativeClient(Join(recovered, hero, roster) with { ResumeToken = resume });
        await resumed.ConnectAsync(token);
        var current = (await SnapshotWhen(resumed, _ => true, token)).Players[0];
        Assert.Equal(progressed.EntityId, current.EntityId);
        Assert.Equal(progressed.Attributes, current.Attributes);
        Assert.Equal(37U, current.StashGold);
        Assert.Null(await roster.LeaveWithHandoffAsync(hero, resumed, token));
        Assert.NotEqual(published.Revision, LocalMultiplayerHeroCheckpoint.Read(path)!.Revision);
    }

    [Fact]
    public async Task MissingOriginalCohortCanKeepItsInterruptedCopyAndCreateFromTheLastSave()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(55));
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("MissingWorld", 0, GameMode.Multiplayer);
        await SaveFromHostAsync(roster, hero, key, token);
        var recipe = LocalMenuHostTests.Recipe(root) with { StorageDirectory = root };
        var archive = LocalMultiplayerHeroCheckpoint.PathForSession(LocalMultiplayerHeroCheckpoint.DirectoryFor(root),
            LocalMultiplayerHeroCheckpoint.Hash(hero.TokenForLocalMultiplayer(recipe.MultiplayerRealm)));
        var last = ReadExport(roster, hero, key).Hero;
        last.Publish(archive, null);
        // Older, unstamped stages carry no origin. They have no role in menu recovery.
        var unstamped = archive + "." + Guid.NewGuid().ToString("N") + ".pending";
        File.Copy(archive, unstamped);
        Assert.False(recipe.HasInterruptedSave(hero));

        var interrupted = last with { Revision = Guid.NewGuid() };
        var missing = Path.Combine(root, $"live-{Guid.NewGuid():N}", "save");
        using (interrupted.PreparePublication(archive, last.Revision, missing)) { }
        var stage = Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(archive)!, "*.pending"),
            file => file != unstamped);
        var interruptedBytes = File.ReadAllBytes(stage);
        var error = await Assert.ThrowsAsync<IOException>(async () => {
            await using var ignored = await CreateAsync();
        });
        Assert.Contains("Use Last Saved Hero", error.Message);
        Assert.Contains("checkpoint is unavailable", error.Message);

        recipe.KeepInterruptedSave(hero);
        Assert.Equal(interruptedBytes, File.ReadAllBytes(Path.ChangeExtension(stage, ".kept")));
        Assert.True(File.Exists(unstamped));
        Assert.Equal(last.Revision, LocalMultiplayerHeroCheckpoint.Read(archive)!.Revision);
        await using var fresh = await CreateAsync();
        Assert.False(recipe.HasInterruptedSave(hero));

        Task<LocalMenuHost> CreateAsync() => LocalMenuHost.StartAsync(recipe, LocalMenuHostTests.Defaults(), hero,
            null, LocalGameStart.New, GameDifficulty.Normal, "Fresh game", "", root, token);
    }

    [Fact]
    public async Task LeaveGameCompactsAFullHistoryAndKeepsSaving()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("FullHistory", 0, GameMode.Multiplayer);
        await SaveFromHostAsync(roster, hero, key, token);

        var receipt = ReadExport(roster, hero, key);
        const ulong legacyRevision = 99990;
        var bare = receipt with { Revision = legacyRevision, Hero = receipt.Hero with {
            HandoffRevision = legacyRevision, HandoffAncestors = [], HandoffEarlierAncestors = [],
        } };
        // A 64-digit JSON string takes 67 bytes per ancestor except for each array's last comma.
        var count = (MultiplayerHeroHandoff.MaximumBytes - bare.Seal(key).Length + 2) / 67;
        var ancestors = Enumerable.Range(1, count).Select(index => index.ToString("x64")).ToArray();
        var full = bare with { Hero = bare.Hero with {
            HandoffAncestors = ancestors[..256], HandoffEarlierAncestors = ancestors[256..],
        } };
        var envelope = full.Seal(key);
        Assert.InRange(envelope.Length, MultiplayerHeroHandoff.MaximumBytes - 66, MultiplayerHeroHandoff.MaximumBytes);
        File.WriteAllBytes(HandoffFile(hero, key), envelope.ToByteArray());

        var directory = LocalMultiplayerHeroCheckpoint.DirectoryFor(root);
        await using var host = Start("compact-full", Multiplayer(), directory, signingKey: key);
        var options = Join(host, hero, roster);
        var previous = full.Hero.History();
        for (int save = 0; save < 2; ++save) {
            await using var client = new AuthoritativeClient(options);
            await client.ConnectAsync(token);
            var current = (await SnapshotWhen(client, _ => true, token)).Players[0];
            Assert.Equal(37U, current.StashGold);
            Assert.Null(await roster.LeaveWithHandoffAsync(hero, client, token));

            var next = ReadExport(roster, hero, key).Hero.History();
            Assert.Equal(MultiplayerHeroProgress.Later, previous.CompareIncoming(next));
            Assert.Equal(previous.Head, next.Ancestors[0]);
            Assert.Contains(ancestors[^1], next.Ancestors);
            Assert.True(next.Ancestors.Count < count);
            previous = next;
        }
        var archive = LocalMultiplayerHeroCheckpoint.Read(
            LocalMultiplayerHeroCheckpoint.PathForSession(directory, LocalMultiplayerHeroCheckpoint.Hash(options.ResumeToken)));
        Assert.NotNull(archive);
        Assert.Equal(previous.Head, archive.History().Head);
    }

    [Fact]
    public async Task HandoffTrimsEarlierLinksToFitTheActualPackedHero()
    {
        using var deadline = Deadline();
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("SizedHistory", 0, GameMode.Multiplayer);
        await SaveFromHostAsync(roster, hero, key, deadline.Token);
        var receipt = ReadExport(roster, hero, key);
        var ancestors = Enumerable.Range(1, 256).Select(index => index.ToString("x64")).ToArray();
        var sized = receipt with { Hero = receipt.Hero with {
            PackedPlayer = new string('x', MultiplayerHeroHandoff.MaximumBytes - 2048),
            HandoffAncestors = ancestors, HandoffEarlierAncestors = [],
        } };
        var result = MultiplayerHeroHandoff.Open(sized.Seal(key), key, GroupFor(key), receipt.OwnerKeyId!);
        var proof = result.Hero.History();
        Assert.Equal(sized.Hero.History().Head, proof.Head);
        Assert.Equal(ancestors[0], proof.Ancestors[0]);
        Assert.Equal(ancestors[^1], proof.Ancestors[^1]);
        Assert.True(proof.Ancestors.Count < ancestors.Length);
    }

    private string HandoffFile(LocalMenuHero hero, byte[] key)
        => Path.Combine(LocalMultiplayerHeroCheckpoint.DirectoryFor(root), $"{hero.Id:N}.{GroupFor(key)}.handoff");

    private async Task<(MultiplayerHeroHandoff Handoff, PlayerSnapshot Progressed)> PlayPortableHeroAsync(
        string directory, LocalHeroRoster roster, LocalMenuHero hero, byte[] key, CancellationToken token,
        PlayerAttribute attribute = PlayerAttribute.Vitality)
    {
        await using var host = Start(directory, Multiplayer(), signingKey: key);
        await using var client = new AuthoritativeClient(Join(host, hero, roster));
        await client.ConnectAsync(token);
        var progressed = await SpendPoint(host, client, token, attribute);
        var exported = await client.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, token);
        Assert.True(exported.Accepted, exported.Detail);
        return (MultiplayerHeroHandoff.Open(exported.MultiplayerHeroHandoff, key,
            GroupFor(key), MultiplayerHeroTransport.RosterKeyId(hero.PrivateToken)), progressed);
    }

    private static async Task ServeLegacyExitAsync(TcpListener listener, byte[] key, ByteString admitted,
        ByteString exported, CancellationToken token)
    {
        using var peer = await listener.AcceptTcpClientAsync(token);
        await using var wire = peer.GetStream();
        var first = (await EnvelopeCodec.ReadAsync(wire, token))!;
        var instance = Guid.NewGuid().ToString("N");
        using var channel = MultiplayerHeroTransport.AcceptProbe(first.MultiplayerHeroProbe, key, instance, out var offer);
        await EnvelopeCodec.WriteAsync(wire, new Envelope { MultiplayerHeroOffer = offer }, token);
        var hello = channel.ReadClientHello((await EnvelopeCodec.ReadAsync(wire, token))!);
        Assert.Equal(admitted, hello.MultiplayerHeroHandoff);
        _ = MultiplayerHeroTransport.VerifyAdmission(offer, hello);
        await EnvelopeCodec.WriteAsync(wire, channel.ProtectServerHello(new ServerHello {
            ProtocolSchemaVersion = Schema, ContentManifestHash = IdentityHash, HostInstanceId = instance,
            SessionToken = hello.ResumeToken, GameMode = GameMode.Multiplayer, TickRateHz = TickRate,
            SupportsMultiplayerHeroHandoff = true, SupportsLeaveGame = true,
        }), token);
        await EnvelopeCodec.WriteAsync(wire, new Envelope { Snapshot = new Snapshot { Tick = 1 } }, token);
        var request = (await EnvelopeCodec.ReadAsync(wire, token))!.SessionMenuRequest;
        Assert.Equal(SessionMenuOperation.LeaveGame, request.Operation);
        await EnvelopeCodec.WriteAsync(wire, new Envelope { SessionMenuAck = new() {
            Accepted = true, RequestId = request.RequestId,
            MultiplayerHeroHandoff = channel.ProtectHandoff(exported, request.RequestId),
        } }, token);
    }
}
