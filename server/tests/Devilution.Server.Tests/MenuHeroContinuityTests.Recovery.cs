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
    public async Task LegacyReceiptKeepsProgressAndItsAdmittedBaseAcrossTheNextJoin()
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
        var group = GroupFor(key);
        var original = roster.ReadHandoff(hero, group);
        var savedBase = ReadExport(roster, hero, key);

        // Generate genuine changed hero bytes through the command and Leave paths. An older keyed peer
        // serializes the same payload without lineage or an owner field inside the packed checkpoint.
        var (next, progressed) = await PlayPortableHeroAsync("legacy-progress", roster, hero, key, token);
        var legacy = (next with {
            Hero = next.Hero with { HandoffAncestors = null, HandoffEarlierAncestors = null, OwnerKeyId = null },
        }).Seal(key);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serving = ServeLegacyExitAsync(listener, key, original, legacy, token);
        await using (var connected = new AuthoritativeClient(LocalMenuHost.JoinOptions(Options(home), hero,
            "127.0.0.1", port, "", null, roster))) {
            await connected.ConnectAsync(token);
            Assert.Null(await roster.LeaveWithHandoffAsync(hero, connected, token));
        }
        await serving;
        Assert.Equal(legacy, roster.ReadHandoff(hero, group));

        // The original host still owns the base commit. Discarding the bridge here would report a false fork.
        var reloaded = new LocalHeroRoster(root);
        await using var returned = new AuthoritativeClient(Join(home, hero, reloaded));
        await returned.ConnectAsync(token);
        var restored = (await SnapshotWhen(returned, _ => true, token)).Players[0];
        Assert.Equal(progressed.Attributes, restored.Attributes);
        Assert.Equal(progressed.StatPoints, restored.StatPoints);
        Assert.Equal(37U, restored.StashGold);
        Assert.Null(await reloaded.LeaveWithHandoffAsync(hero, returned, token));
        Assert.Contains(savedBase.Hero.History().Head, ReadExport(reloaded, hero, key).Hero.History().Ancestors);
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
        var path = Path.Combine(LocalMultiplayerHeroCheckpoint.DirectoryFor(root), $"{hero.Id:N}.{GroupFor(key)}.handoff");
        File.WriteAllBytes(path, changed.ToByteArray());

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
    public async Task InterruptedArchivePublicationRecoversExactlyTheCommittedCohort(bool committed)
    {
        using var deadline = Deadline();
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
        var interrupted = Start("interrupted", Multiplayer(stashGold: 37), directory, signingKey: key);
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

        // Until the cohort has recovered its stage, the shared archive still has its prior revision.
        await using var recovered = Start("interrupted", Multiplayer(), directory, signingKey: key);
        var published = LocalMultiplayerHeroCheckpoint.Read(path)!;
        if (committed)
            Assert.NotEqual(before, published.Revision);
        else
            Assert.Equal(before, published.Revision);
        await using var resumed = new AuthoritativeClient(Join(recovered, hero, roster) with { ResumeToken = resume });
        await resumed.ConnectAsync(token);
        var current = (await SnapshotWhen(resumed, _ => true, token)).Players[0];
        Assert.Equal(progressed.EntityId, current.EntityId);
        Assert.Equal(progressed.Attributes, current.Attributes);
        Assert.Equal(37U, current.StashGold);
        Assert.Null(await roster.LeaveWithHandoffAsync(hero, resumed, token));
        Assert.NotEqual(published.Revision, LocalMultiplayerHeroCheckpoint.Read(path)!.Revision);
    }

    private async Task<(MultiplayerHeroHandoff Handoff, PlayerSnapshot Progressed)> PlayPortableHeroAsync(
        string directory, LocalHeroRoster roster, LocalMenuHero hero, byte[] key, CancellationToken token)
    {
        await using var host = Start(directory, Multiplayer(), signingKey: key);
        await using var client = new AuthoritativeClient(Join(host, hero, roster));
        await client.ConnectAsync(token);
        var progressed = await SpendPoint(host, client, token, PlayerAttribute.Vitality);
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
