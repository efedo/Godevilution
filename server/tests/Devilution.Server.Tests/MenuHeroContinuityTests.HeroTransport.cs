using System.Net;
using System.Net.Sockets;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class MenuHeroContinuityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AJoinDoesNotDiscloseAnExistingHandoffToAnUnverifiedPeer(bool forgedOffer)
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("PrivateHero", 0, GameMode.Multiplayer);
        await SaveFromHostAsync(roster, hero, key, token);
        var group = GroupFor(key);
        Assert.False(roster.ReadHandoff(hero, group).IsEmpty);

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var observing = Observe();
        var options = LocalMenuHost.JoinOptions(new("127.0.0.1", port, "test-client", Schema, IdentityHash),
            hero, "127.0.0.1", port, "", null, roster);
        await using var client = new AuthoritativeClient(options);
        var failure = await Record.ExceptionAsync(() => client.ConnectAsync(token));
        await observing;
        if (forgedOffer)
            Assert.Contains("hero-transfer identity", Assert.IsType<InvalidDataException>(failure).Message);
        else
            Assert.Equal("ordinary endpoint admission", Assert.IsType<InvalidDataException>(failure).Message);

        async Task Observe()
        {
            using var first = await listener.AcceptTcpClientAsync(token);
            await using var transport = first.GetStream();
            var probe = (await EnvelopeCodec.ReadAsync(transport, token))!;
            Assert.Equal(Envelope.PayloadOneofCase.MultiplayerHeroProbe, probe.PayloadCase);
            if (forgedOffer) {
                var differentKey = MultiplayerHeroHandoff.ReadSigningKey(new string('c', 64))!;
                using var different = MultiplayerHeroTransport.AcceptProbe(probe.MultiplayerHeroProbe, differentKey,
                    Guid.NewGuid().ToString("N"), out var wrong);
                wrong.GroupId = group;
                await EnvelopeCodec.WriteAsync(transport, new Envelope { MultiplayerHeroOffer = wrong }, token);
                Assert.True(await EnvelopeCodec.ReadAsync(transport, token) is null,
                    "The client sent another frame after an unverified offer.");
                return;
            }

            await EnvelopeCodec.WriteAsync(transport, new Envelope {
                Error = new() { Code = ProtocolErrorCode.InvalidMessage, Detail = "The first envelope must be a client hello." },
            }, token);
            using var fallback = await listener.AcceptTcpClientAsync(token);
            await using var ordinary = fallback.GetStream();
            var hello = (await EnvelopeCodec.ReadAsync(ordinary, token))!.ClientHello;
            Assert.Equal(hero.TokenForMultiplayerHost("127.0.0.1", port), hello.ResumeToken);
            Assert.Empty(hello.MultiplayerHeroId);
            Assert.Empty(hello.MultiplayerHeroHandoff);
            Assert.Empty(hello.MultiplayerHeroOwnerProof);
            await EnvelopeCodec.WriteAsync(ordinary, new Envelope {
                Error = new() { Code = ProtocolErrorCode.InvalidMessage, Detail = "ordinary endpoint admission" },
            }, token);
        }
    }

    [Fact]
    public async Task HandoffAdmissionRequiresTheOwnerAndTheCurrentHostChallengeAndResumeToken()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("BoundHero", 0, GameMode.Multiplayer);
        await SaveFromHostAsync(roster, hero, key, token);
        await using var destination = Start("bound-target", Multiplayer(), signingKey: key);
        var saved = roster.ReadHandoff(hero, GroupFor(key));
        var options = Join(destination, hero, roster);

        var original = new ClientHello {
            ClientBuildId = "owner-proof-test", ProtocolSchemaVersion = Schema, ContentManifestHash = IdentityHash,
            ResumeToken = options.ResumeToken, ExpectedGameMode = GameMode.Multiplayer, RequestedCharacterName = hero.Name,
            SupportsClockGatedCommands = true, SupportsSessionMenu = true, SupportsPersistentSessionMenu = true,
            MultiplayerHeroId = hero.HandoffId(), MultiplayerHeroHandoff = saved,
        };
        Envelope? earlierProtected = null;
        var rejected = await AttemptWire((offer, secure) => {
            MultiplayerHeroTransport.SignAdmission(offer, original, hero.PrivateToken);
            var changedToken = original.Clone();
            changedToken.ResumeToken = Guid.NewGuid().ToString("N");
            return earlierProtected = secure.ProtectClientHello(changedToken);
        });
        Assert.Contains("challenge and session", ErrorDetail(rejected));
        var reissuedCiphertext = await AttemptWire((_, _) => earlierProtected!);
        Assert.Contains("does not belong to this connection", ErrorDetail(reissuedCiphertext));
        rejected = await Attempt(_ => original.Clone());
        Assert.Contains("challenge and session", ErrorDetail(rejected));
        rejected = await Attempt(offer => {
            var wrongOwner = original.Clone();
            MultiplayerHeroTransport.SignAdmission(offer, wrongOwner, Guid.NewGuid());
            return wrongOwner;
        });
        Assert.Contains("different roster owner", ErrorDetail(rejected));
        Assert.Empty(destination.ActiveSessionIds);

        // The old unprotected ClientHello can still join by endpoint, but cannot import or export a handoff.
        using (var plain = new TcpClient()) {
            await plain.ConnectAsync("127.0.0.1", destination.Port, token);
            await using var stream = plain.GetStream();
            var old = original.Clone();
            old.ResumeToken = Guid.NewGuid().ToString("N");
            old.MultiplayerHeroOwnerKey = old.MultiplayerHeroOwnerProof = ByteString.Empty;
            await EnvelopeCodec.WriteAsync(stream, new Envelope { ClientHello = old }, token);
            Assert.False((await EnvelopeCodec.ReadAsync(stream, token))!.ServerHello.SupportsMultiplayerHeroHandoff);
            Assert.Equal(0U, (await EnvelopeCodec.ReadAsync(stream, token))!.Snapshot.Players[0].StashGold);
        }

        await using var legitimate = new AuthoritativeClient(options);
        await legitimate.ConnectAsync(token);
        Assert.Equal(37U, (await SnapshotWhen(legitimate, _ => true, token)).Players[0].StashGold);
        var alias = await Attempt(offer => {
            var other = original.Clone();
            other.ResumeToken = Guid.NewGuid().ToString("N");
            MultiplayerHeroTransport.SignAdmission(offer, other, hero.PrivateToken);
            return other;
        });
        Assert.Contains("bound to a different session", ErrorDetail(alias));

        await legitimate.ReconnectAsync(token);
        Assert.Equal(37U, (await SnapshotWhen(legitimate, _ => true, token)).Players[0].StashGold);

        static string ErrorDetail(Envelope response)
        {
            Assert.Equal(Envelope.PayloadOneofCase.Error, response.PayloadCase);
            return response.Error.Detail;
        }

        Task<Envelope> Attempt(Func<MultiplayerHeroOffer, ClientHello> form)
            => AttemptWire((offer, secure) => secure.ProtectClientHello(form(offer)));

        async Task<Envelope> AttemptWire(Func<MultiplayerHeroOffer, MultiplayerHeroChannel, Envelope> form)
        {
            using var peer = new TcpClient();
            await peer.ConnectAsync("127.0.0.1", destination.Port, token);
            await using var wire = peer.GetStream();
            using var agreement = MultiplayerHeroTransport.CreateAgreement();
            var probe = MultiplayerHeroTransport.Probe(agreement);
            await EnvelopeCodec.WriteAsync(wire, new Envelope { MultiplayerHeroProbe = probe }, token);
            var offer = (await EnvelopeCodec.ReadAsync(wire, token))!.MultiplayerHeroOffer;
            using var secure = MultiplayerHeroTransport.VerifyHost(agreement, probe, offer);
            await EnvelopeCodec.WriteAsync(wire, form(offer, secure), token);
            return (await EnvelopeCodec.ReadAsync(wire, token))!;
        }
    }

    [Fact]
    public async Task AnIndependentlyKeyedHostResumesItsEndpointHeroAndSavesToItsOwnGroup()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var firstKey = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var secondKey = MultiplayerHeroHandoff.ReadSigningKey(new string('c', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("TwoGroups", 0, GameMode.Multiplayer);
        await using var independent = Start("independent", Multiplayer(stashGold: 9), signingKey: secondKey);
        var endpoint = Join(independent, hero, roster);
        PlayerSnapshot before;
        await using (var started = new AuthoritativeClient(endpoint)) {
            await started.ConnectAsync(token);
            before = await SpendPoint(started, token);
        }

        await SaveFromHostAsync(roster, hero, firstKey, token);
        var first = roster.ReadHandoff(hero, GroupFor(firstKey));
        await using var returning = new AuthoritativeClient(endpoint);
        await returning.ConnectAsync(token);
        var resumed = (await SnapshotWhen(returning, _ => true, token)).Players[0];
        Assert.Equal(before.EntityId, resumed.EntityId);
        Assert.Equal(before.Attributes, resumed.Attributes);
        Assert.Equal(9U, resumed.StashGold);
        await roster.LeaveWithHandoffAsync(hero, returning, token);
        Assert.Equal(GroupFor(secondKey), ReadExport(roster, hero, secondKey).GroupId);
        Assert.Equal(first, roster.ReadHandoff(hero, GroupFor(firstKey)));
    }

    [Fact]
    public async Task KeyedLocalShutdownKeepsTheNewerArchiveOverTheLastExportedHandoff()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("LocalGuest", 0, GameMode.Multiplayer);
        var directory = LocalMultiplayerHeroCheckpoint.DirectoryFor(root);
        var realmToken = hero.TokenForLocalMultiplayer(LocalMultiplayerHeroCheckpoint.RealmFor(root));
        PlayerSnapshot newest;
        await using (var local = Start("keyed-local", Multiplayer(stashGold: 9), directory, signingKey: key)) {
            var endpoint = Join(local, hero, roster) with { ResumeToken = realmToken };
            await using (var first = new AuthoritativeClient(endpoint)) {
                await first.ConnectAsync(token);
                await SpendPoint(first, token);
                await roster.LeaveWithHandoffAsync(hero, first, token);
            }
            await using var connected = new AuthoritativeClient(endpoint);
            await connected.ConnectAsync(token);
            newest = await SpendPoint(connected, token);
            // Local host disposal saves the connected guest without issuing a remote Leave Game ACK.
            await local.DisposeAsync();
        }
        Assert.Equal(1UL, ReadExport(roster, hero, key).Revision);
        await using var next = Start("next-local", Multiplayer(), directory, signingKey: key);
        await using var recovered = new AuthoritativeClient(Join(next, hero, roster) with { ResumeToken = realmToken });
        await recovered.ConnectAsync(token);
        var resumed = (await SnapshotWhen(recovered, _ => true, token)).Players[0];
        Assert.Equal(newest.StatPoints, resumed.StatPoints);
        Assert.Equal(newest.Attributes, resumed.Attributes);
        await roster.LeaveWithHandoffAsync(hero, recovered, token);
        Assert.Equal(3UL, ReadExport(roster, hero, key).Revision);

        await using (var remote = Start("next-remote", Multiplayer(), signingKey: key)) {
            await using var remoteClient = new AuthoritativeClient(Join(remote, hero, roster));
            await remoteClient.ConnectAsync(token);
            newest = await SpendPoint(remoteClient, token);
            await roster.LeaveWithHandoffAsync(hero, remoteClient, token);
        }

        await using var localAgain = Start("local-again", Multiplayer(), directory, signingKey: key);
        await using var remoteProgress = new AuthoritativeClient(Join(localAgain, hero, roster) with { ResumeToken = realmToken });
        await remoteProgress.ConnectAsync(token);
        var nextProgress = (await SnapshotWhen(remoteProgress, _ => true, token)).Players[0];
        Assert.Equal(newest.StatPoints, nextProgress.StatPoints);
        Assert.Equal(newest.Attributes, nextProgress.Attributes);
        Assert.True((await remoteProgress.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, token)).Accepted);
    }

    private async Task SaveFromHostAsync(LocalHeroRoster roster, LocalMenuHero hero, byte[] key, CancellationToken token)
    {
        await using var source = Start("private-source", Multiplayer(stashGold: 37), signingKey: key);
        await using var client = new AuthoritativeClient(Join(source, hero, roster));
        await client.ConnectAsync(token);
        await roster.LeaveWithHandoffAsync(hero, client, token);
    }
}
