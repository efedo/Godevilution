using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class MainSnapshotAdmissionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReconnectingKeepsNativeBarrelBoundToTheStillDisplayedAdmittedSnapshot(bool rejectedSnapshot)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = new RecoveryPeer(false, recoveryGate: gate.Task, snapshotFactory: NativeBarrelSnapshot);
        peer.Start();
        var time = new ManualTimeProvider();
        await using var scene = new Main();
        scene.SetReconnectTime(time);
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene(), scene.AdmissionStatus);
        AssertNativeBarrel(scene);

        if (rejectedSnapshot) {
            Assert.False(scene.PumpAdmissionScene([new(Snapshot: BadReference(scene.AdmissionModel.Snapshot!))]));
            time.AdvanceMilliseconds(250);
        } else {
            await client.DisconnectAsync();
            scene.PumpAdmissionScene();
        }
        await UntilAsync(() => peer.Handshakes == 2);
        Assert.False(client.InitialConnectionObservation!.AdmissionCompleted);
        Assert.False(client.IsConnected);
        AssertNativeBarrel(scene); // The new handshake cannot revoke the snapshot we are still drawing.
        gate.SetResult();
        await UntilAsync(() => { scene.PumpAdmissionScene(); return client.IsConnected; });
        await scene.AdmissionReconnectTask!;
        AssertNativeBarrel(scene);
    }

    [Fact]
    public async Task ARejectedInitialSnapshotNeverAdmitsItsContentForRendering()
    {
        await using var peer = new RecoveryPeer(false, snapshotFactory: tick => {
            var bad = NativeBarrelSnapshot(tick); bad.Players[0].Life = 65; return bad;
        });
        peer.Start();
        await using var scene = new Main();
        scene.SetReconnectTime(new ManualTimeProvider());
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(client.InitialConnectionObservation!.AdmissionCompleted); // Only the transport was admitted.
        Assert.False(scene.PumpAdmissionScene());
        Assert.Null(scene.AdmissionModel.Snapshot);
        Assert.Null(scene.AdmittedNativeContentManifestHash);
        Assert.IsType<InvalidDataException>(scene.AdmissionFailure);
    }

    [Fact]
    public async Task OlderPeersWithoutSnapshotIdentityUseTheirAdmittedHandshakeBinding()
    {
        await using var peer = new RecoveryPeer(false, snapshotFactory: tick => {
            var snapshot = NativeBarrelSnapshot(tick);
            snapshot.ContentManifestHash = ""; snapshot.RulesetIdentityHash = "";
            return snapshot;
        });
        peer.Start();
        await using var scene = new Main();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.Null(scene.AdmittedNativeContentManifestHash);
        Assert.True(scene.PumpAdmissionScene());
        AssertNativeBarrel(scene);
    }

    [Fact]
    public async Task RecoveryUsesTheOldArtUntilTheReplacementContentPassesModelAdmission()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = new RecoveryPeer(false, recoveryGate: gate.Task, snapshotFactory: tick => {
            var snapshot = NativeBarrelSnapshot(tick);
            if (tick > 12) snapshot.ContentManifestHash = new string('e', 64);
            return snapshot;
        });
        peer.Start();
        await using var scene = new Main();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        await client.DisconnectAsync();
        scene.PumpAdmissionScene();
        await UntilAsync(() => peer.Handshakes == 2);
        gate.SetResult();
        await scene.AdmissionReconnectTask!;
        Assert.Equal(new string('e', 64), client.ServerIdentity!.ContentManifestHash);
        AssertNativeBarrel(scene); // A completed handshake alone cannot relabel the old snapshot.
        Assert.True(scene.PumpAdmissionScene());
        AssertNativeBarrel(scene, 'e');
    }

    private static Snapshot NativeBarrelSnapshot(ulong tick)
    {
        var snapshot = FullSnapshot(tick);
        snapshot.Players[0].LevelId = 1;
        snapshot.LevelGeometry[0].LevelId = 1;
        snapshot.Objects.Add(new ObjectSnapshot { EntityId = 151003217, ObjectId = 58, LevelId = 1, NativeObjectId = 58,
            PositionX = 2, PositionY = 2, AnimationFrame = 1, NativeBarrelMeleeBreakable = true });
        return snapshot;
    }

    private static void AssertNativeBarrel(Main scene, char content = 'c')
    {
        var hash = scene.AdmittedNativeContentManifestHash;
        Assert.Equal(new string(content, 64), hash);
        var pack = NativeObjectCatalogTestData.ParseJson();
        pack["profileBindings"]![0]!["contentManifestHash"] = new string(content, 64);
        Assert.True(NativeObjectCatalog.TryParse(NativeObjectCatalogTestData.Repack(pack),
            out var catalog, out var errors), string.Join(" ", errors));
        var snapshot = scene.AdmissionModel.Snapshot!;
        var barrel = Assert.Single(snapshot.Objects);
        Assert.True(NativeObjectPresentation.TryResolve(catalog, barrel, hash, 1, out var frame, out var diagnostic), diagnostic);
        Assert.NotNull(frame);
    }
}
