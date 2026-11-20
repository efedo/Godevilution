using System.Net;
using System.Net.Sockets;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class MenuHeroContinuityTests
{
    [Theory]
    [InlineData("legacy")]
    [InlineData("empty")]
    [InlineData("substituted")]
    [InlineData("forged")]
    public async Task RosterReconnectNeverReleasesCredentialsToADowngradedOrSubstitutedHost(string response)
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
        const string password = "test-password";
        ClientConnectionOptions Connection(LocalHeroRoster from)
            => LocalMenuHost.JoinOptions(new("127.0.0.1", port, "test-client", Schema, IdentityHash),
                hero, "127.0.0.1", port, password, null, from);

        var hostInstance = Guid.NewGuid().ToString("N");
        var firstConnection = AcceptPinnedEndpoint();
        await using (var first = new AuthoritativeClient(Connection(roster))) {
            await first.ConnectAsync(token);
            await firstConnection;
        }

        // A fresh client process must use the same pin before sending any credential.
        await using var returning = new AuthoritativeClient(Connection(new LocalHeroRoster(root)));
        var reconnect = returning.ConnectAsync(token);
        var observing = RejectSubstitute(reconnect);
        var failure = await Assert.ThrowsAsync<InvalidDataException>(() => reconnect);
        await observing;
        Assert.False(listener.Pending(), "The client opened a second connection after the failed roster handshake.");
        Assert.Contains(response switch {
            "forged" => "hero-transfer identity",
            "substituted" => "host key differs",
            _ => "did not authenticate",
        }, failure.Message);

        async Task AcceptPinnedEndpoint()
        {
            using var peer = await listener.AcceptTcpClientAsync(token);
            await using var wire = peer.GetStream();
            var request = (await EnvelopeCodec.ReadAsync(wire, token))!;
            Assert.NotNull(request.MultiplayerHeroProbe);
            using var channel = MultiplayerHeroTransport.AcceptProbe(request.MultiplayerHeroProbe, key, hostInstance, out var offer);
            await EnvelopeCodec.WriteAsync(wire, new Envelope { MultiplayerHeroOffer = offer }, token);
            var hello = channel.ReadClientHello((await EnvelopeCodec.ReadAsync(wire, token))!);
            Assert.True(hello.ResumeToken == hero.TokenForMultiplayerHost("127.0.0.1", port) && hello.GamePassword == password);
            Assert.Equal(MultiplayerHeroHandoff.ReadPayload(hello.MultiplayerHeroHandoff).HeroId, hello.MultiplayerHeroId);
            Assert.Equal(MultiplayerHeroTransport.RosterKeyId(hero.PrivateToken), MultiplayerHeroTransport.VerifyAdmission(offer, hello));
            await EnvelopeCodec.WriteAsync(wire, channel.ProtectServerHello(new ServerHello {
                ProtocolSchemaVersion = Schema, ContentManifestHash = IdentityHash,
                HostInstanceId = hostInstance, SessionToken = hello.ResumeToken, SupportsMultiplayerHeroHandoff = true,
                GameMode = GameMode.Multiplayer, TickRateHz = 20,
            }), token);
            await EnvelopeCodec.WriteAsync(wire, new Envelope { Snapshot = new Snapshot { Tick = 1 } }, token);
        }

        async Task RejectSubstitute(Task reconnect)
        {
            using var peer = await listener.AcceptTcpClientAsync(token);
            await using var wire = peer.GetStream();
            var request = (await EnvelopeCodec.ReadAsync(wire, token))!;
            Assert.NotNull(request.MultiplayerHeroProbe);
            if (response == "legacy") {
                await EnvelopeCodec.WriteAsync(wire, new Envelope {
                    Error = new() { Code = ProtocolErrorCode.InvalidMessage, Detail = "The first envelope must be a client hello." },
                }, token);
                // A vulnerable client opens another socket and presents the credentials there.
                // Answer it so the test fails immediately and never prints the secret fields.
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
                var attemptedFallback = listener.AcceptTcpClientAsync(stop.Token).AsTask();
                if (await Task.WhenAny(attemptedFallback, reconnect) == attemptedFallback) {
                    using var fallback = await attemptedFallback;
                    await using var fallbackWire = fallback.GetStream();
                    _ = await EnvelopeCodec.ReadAsync(fallbackWire, token);
                    await EnvelopeCodec.WriteAsync(fallbackWire, new Envelope { Error = new() { Detail = "unexpected fallback" } }, token);
                    Assert.Fail("Roster admission opened a plaintext fallback connection.");
                }
                stop.Cancel();
                try {
                    using var fallback = await attemptedFallback;
                    Assert.Fail("Roster admission opened a plaintext fallback connection.");
                } catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                return;
            }
            if (response == "empty")
                await EnvelopeCodec.WriteAsync(wire, new Envelope { MultiplayerHeroOffer = new() }, token);
            else {
                var differentKey = MultiplayerHeroHandoff.ReadSigningKey(new string('c', 64))!;
                using var different = MultiplayerHeroTransport.AcceptProbe(request.MultiplayerHeroProbe, differentKey,
                    hostInstance, out var differentOffer);
                if (response == "forged") differentOffer.GroupId = group;
                await EnvelopeCodec.WriteAsync(wire, new Envelope { MultiplayerHeroOffer = differentOffer }, token);
            }
            await Closed();

            async Task Closed()
            {
                if (await EnvelopeCodec.ReadAsync(wire, token) is null) return;
                await EnvelopeCodec.WriteAsync(wire, new Envelope { Error = new() { Detail = "unexpected credentials" } }, token);
                Assert.Fail("Roster admission sent another frame before the verified endpoint matched.");
            }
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

        Task<Envelope> AttemptWire(Func<MultiplayerHeroOffer, MultiplayerHeroChannel, Envelope> form)
            => SendProtectedHelloAsync(destination, form, token);
    }

    private static async Task<Envelope> SendProtectedHelloAsync(AuthoritativeTcpServer target,
        Func<MultiplayerHeroOffer, MultiplayerHeroChannel, Envelope> form, CancellationToken token)
    {
        using var peer = new TcpClient();
        await peer.ConnectAsync("127.0.0.1", target.Port, token);
        await using var wire = peer.GetStream();
        using var agreement = MultiplayerHeroTransport.CreateAgreement();
        var probe = MultiplayerHeroTransport.Probe(agreement);
        await EnvelopeCodec.WriteAsync(wire, new Envelope { MultiplayerHeroProbe = probe }, token);
        var offer = (await EnvelopeCodec.ReadAsync(wire, token))!.MultiplayerHeroOffer;
        using var channel = MultiplayerHeroTransport.VerifyHost(agreement, probe, offer);
        await EnvelopeCodec.WriteAsync(wire, form(offer, channel), token);
        var reply = (await EnvelopeCodec.ReadAsync(wire, token))!;
        return reply.PayloadCase == Envelope.PayloadOneofCase.MultiplayerHeroProtected
            ? new Envelope { ServerHello = channel.ReadServerHello(reply) } : reply;
    }

    [Fact]
    public async Task OwnerBoundCohortRejectsPlainResumeAndStillAllowsOrdinaryDirectConnect()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("BoundResume", 0, GameMode.Multiplayer);
        PlayerSnapshot first;
        string existingToken;
        await using (var host = Start("bound-cold", Multiplayer(stashGold: 37))) {
            await using var owner = new AuthoritativeClient(Join(host, hero, roster));
            await owner.ConnectAsync(token);
            first = await SpendPoint(host, owner, token);
            existingToken = owner.SessionToken;
        }

        var hostKeyPath = Path.Combine(root, "bound-cold", ".multiplayer-hero-key");
        var hostGroup = GroupFor(File.ReadAllBytes(hostKeyPath));
        await using var cold = Start("bound-cold", Multiplayer());
        await using (var plain = new AuthoritativeClient(Options(cold) with { ResumeToken = existingToken })) {
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => plain.ConnectAsync(token));
            Assert.Contains("requires proof of its roster owner", error.Message);
        }

        await using (var direct = new AuthoritativeClient(Options(cold))) {
            await direct.ConnectAsync(token);
            Assert.True(direct.IsConnected);
            await direct.ReconnectAsync(token);
            Assert.True(direct.IsConnected);
        }

        await using var proved = new AuthoritativeClient(Join(cold, hero, roster) with { ResumeToken = existingToken });
        await proved.ConnectAsync(token);
        var restored = (await SnapshotWhen(proved, _ => true, token)).Players[0];
        Assert.Equal(first.EntityId, restored.EntityId);
        Assert.Equal(first.Attributes, restored.Attributes);
        Assert.Equal(37U, restored.StashGold);
        Assert.Null(await roster.LeaveWithHandoffAsync(hero, proved, token));
        Assert.False(roster.ReadHandoff(hero, hostGroup).IsEmpty);
    }

    [Fact]
    public async Task AClaimedLegacyLabelCannotReserveOrTakeOverAnotherRosterKey()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("RealOwner", 0, GameMode.Multiplayer);
        var other = roster.Create("OtherPlayer", 0, GameMode.Multiplayer);
        await using var host = Start("first-use", Multiplayer(), signingKey: key);
        var options = Join(host, hero, roster);

        var otherSession = Guid.NewGuid().ToString("N");
        Assert.NotNull((await ProveLegacyLabel(otherSession)).ServerHello);

        await using var actual = new AuthoritativeClient(options);
        await actual.ConnectAsync(token);
        Assert.Equal(hero.Name, (await SnapshotWhen(actual, _ => true, token)).Players[0].CharacterName);
        Assert.Equal(2, host.ActiveSessionIds.Count);

        var refusal = await ProveLegacyLabel(options.ResumeToken);
        Assert.Equal(Envelope.PayloadOneofCase.Error, refusal.PayloadCase);
        Assert.Contains("requires proof of its roster owner", refusal.Error.Detail);

        Task<Envelope> ProveLegacyLabel(string resumeToken)
            => SendProtectedHelloAsync(host, (offer, channel) => {
                var hello = new ClientHello {
                    ClientBuildId = "legacy-roster-id", ProtocolSchemaVersion = Schema, ContentManifestHash = IdentityHash,
                    SupportsClockGatedCommands = true, SupportsSessionMenu = true, SupportsPersistentSessionMenu = true,
                    ResumeToken = resumeToken, RequestedCharacterName = other.Name,
                    MultiplayerHeroId = hero.HandoffId(),
                };
                MultiplayerHeroTransport.SignAdmission(offer, hello, other.PrivateToken);
                return channel.ProtectClientHello(hello);
            }, token);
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
            before = await SpendPoint(independent, started, token);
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
                await SpendPoint(local, first, token);
                await roster.LeaveWithHandoffAsync(hero, first, token);
            }
            await using var connected = new AuthoritativeClient(endpoint);
            await connected.ConnectAsync(token);
            newest = await SpendPoint(local, connected, token);
            // Local host disposal saves the connected guest without issuing a remote Leave Game ACK.
            await local.DisposeAsync();
        }
        Assert.Equal(1UL, ReadExport(roster, hero, key).Revision);
        await using var next = Start("next-local", Multiplayer(), directory, signingKey: key);
        await using (var direct = new AuthoritativeClient(Options(next) with { ResumeToken = realmToken })) {
            var refused = await Assert.ThrowsAsync<InvalidDataException>(() => direct.ConnectAsync(token));
            Assert.Contains("archive requires proof of its roster owner", refused.Message);
        }
        Assert.Empty(next.ActiveSessionIds);
        var archive = LocalMultiplayerHeroCheckpoint.Read(
            LocalMultiplayerHeroCheckpoint.PathForSession(directory, LocalMultiplayerHeroCheckpoint.Hash(realmToken)));
        Assert.Equal(MultiplayerHeroTransport.RosterKeyId(hero.PrivateToken), archive!.OwnerKeyId);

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
            newest = await SpendPoint(remote, remoteClient, token);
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

    [Fact]
    public async Task EqualRevisionLocalShutdownAndRemoteExitPreserveBothBranchesOnConflict()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("ForkedHero", 0, GameMode.Multiplayer);
        var directory = LocalMultiplayerHeroCheckpoint.DirectoryFor(root);
        var realmToken = hero.TokenForLocalMultiplayer(LocalMultiplayerHeroCheckpoint.RealmFor(root));
        const ulong baseRevision = 1;
        await using (var local = Start("fork-local", Multiplayer(stashGold: 9), directory, signingKey: key)) {
            var options = Join(local, hero, roster) with { ResumeToken = realmToken };
            await using (var origin = new AuthoritativeClient(options)) {
                await origin.ConnectAsync(token);
                await roster.LeaveWithHandoffAsync(hero, origin, token);
            }
            await using var connected = new AuthoritativeClient(options);
            await connected.ConnectAsync(token);
            await SpendPoint(local, connected, token, PlayerAttribute.Strength);
            await local.DisposeAsync();
        }

        var path = LocalMultiplayerHeroCheckpoint.PathForSession(directory, LocalMultiplayerHeroCheckpoint.Hash(realmToken));
        var archive = LocalMultiplayerHeroCheckpoint.Read(path)!;
        Assert.Equal(baseRevision, ReadExport(roster, hero, key).Revision);
        await using (var remote = Start("fork-remote", Multiplayer(), signingKey: key)) {
            await using var connected = new AuthoritativeClient(Join(remote, hero, roster));
            await connected.ConnectAsync(token);
            await SpendPoint(remote, connected, token, PlayerAttribute.Vitality);
            await roster.LeaveWithHandoffAsync(hero, connected, token);
        }
        var export = ReadExport(roster, hero, key);
        Assert.Equal(archive.HandoffRevision, export.Revision);
        Assert.NotEqual(archive.PackedPlayer, export.Hero.PackedPlayer);
        var localBytes = File.ReadAllBytes(path);
        var remoteBytes = roster.ReadHandoff(hero, GroupFor(key));

        await using var next = Start("fork-return", Multiplayer(), directory, signingKey: key);
        await using var returning = new AuthoritativeClient(Join(next, hero, roster) with { ResumeToken = realmToken });
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => returning.ConnectAsync(token));
        Assert.Contains("conflicting saved progress", error.Message);
        Assert.Empty(next.ActiveSessionIds);
        Assert.Equal(localBytes, File.ReadAllBytes(path));
        Assert.Equal(remoteBytes, roster.ReadHandoff(hero, GroupFor(key)));
    }

    [Fact]
    public async Task ClientSavePreservesAnEqualRevisionReceiptFromAnotherBranch()
    {
        using var deadline = Deadline();
        var token = deadline.Token;
        var key = MultiplayerHeroHandoff.ReadSigningKey(new string('b', 64))!;
        var roster = new LocalHeroRoster(root);
        var hero = roster.Create("TwoReceipts", 0, GameMode.Multiplayer);
        await SaveFromHostAsync(roster, hero, key, token);
        await using var first = Start("save-a", Multiplayer(), signingKey: key);
        await using var second = Start("save-b", Multiplayer(), signingKey: key);
        await using var a = new AuthoritativeClient(Join(first, hero, roster));
        await using var b = new AuthoritativeClient(Join(second, hero, roster));
        await a.ConnectAsync(token);
        await b.ConnectAsync(token);
        await SpendPoint(first, a, token, PlayerAttribute.Strength);
        await SpendPoint(second, b, token, PlayerAttribute.Vitality);
        await roster.LeaveWithHandoffAsync(hero, a, token);
        var primary = roster.ReadHandoff(hero, GroupFor(key));
        var warning = await roster.LeaveWithHandoffAsync(hero, b, token);
        Assert.Contains("Both copies were kept", warning);
        Assert.Equal(primary, roster.ReadHandoff(hero, GroupFor(key)));

        var conflict = Assert.Single(Directory.GetFiles(LocalMultiplayerHeroCheckpoint.DirectoryFor(root), "*.conflict"));
        var preserved = MultiplayerHeroHandoff.Open(ByteString.CopyFrom(File.ReadAllBytes(conflict)), key, GroupFor(key),
            MultiplayerHeroTransport.RosterKeyId(hero.PrivateToken));
        var prior = MultiplayerHeroHandoff.ReadPayload(primary);
        Assert.Equal(prior.Revision, preserved.Revision);
        Assert.Equal(MultiplayerHeroProgress.Conflict, prior.Hero.History().CompareIncoming(preserved.Hero.History()));
    }

    private async Task SaveFromHostAsync(LocalHeroRoster roster, LocalMenuHero hero, byte[] key, CancellationToken token)
    {
        await using var source = Start("private-source", Multiplayer(stashGold: 37), signingKey: key);
        await using var client = new AuthoritativeClient(Join(source, hero, roster));
        await client.ConnectAsync(token);
        await roster.LeaveWithHandoffAsync(hero, client, token);
    }
}
