using System.Collections;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class SnapshotReferenceTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffLevelMovementOnlyAllowsNegotiatedLevelScopedIdleReferences(bool scoped)
    {
        var source = TownSnapshot(large: true);
        source.Monsters.Add(new MonsterSnapshot { EntityId = 2, LevelId = 1, MonsterId = 1,
            HitPoints = 1, MaxHitPoints = 1, Alive = true, Moving = true,
            PositionX = 1, PositionY = 1, FuturePositionX = 1, FuturePositionY = 2,
            MovementStartedTick = 0, MovementEffectTick = 8 });
        var cache = new AuthoritativeSnapshotGeometryCache(scoped);
        var model = new AuthoritativeClientModel();
        AuthoritativeClientMessage Message(Snapshot wire) => new(Snapshot: RoundTrip(wire)) { LevelScopedIdleReferences = scoped };
        model.Apply(Message(cache.Project(source)));
        source.Tick++;
        var reference = RoundTrip(cache.Project(source));
        Assert.Equal(scoped, reference.StateUnchanged);
        model.Apply(new(Snapshot: reference) { LevelScopedIdleReferences = scoped });
        Assert.Equal(source, model.Snapshot);

        if (scoped) {
            var payload = new Envelope { Snapshot = reference }.ToByteArray();
            void Poll() => model.Apply(AuthoritativeClientMessage.FromEnvelope(Envelope.Parser.ParseFrom(payload))
                with { LevelScopedIdleReferences = true });
            Action<int> poll = _ => Poll();
            HotPathAllocation.Warm(poll);
            var allocated = HotPathAllocation.Measure(poll, 512).Bytes;
            output.WriteLine($"Town with off-level movement: {payload.Length} wire bytes, {allocated / 512d:F0} B/poll.");
            Assert.InRange(allocated, 0, 512L * 8192);
            // An old receiver never trusts this relaxed policy without negotiation.
            var legacy = new AuthoritativeClientModel();
            var legacyCache = new AuthoritativeSnapshotGeometryCache();
            legacy.Apply(new(Snapshot: RoundTrip(legacyCache.Project(source))));
            Assert.Throws<InvalidDataException>(() => legacy.Apply(new(Snapshot: reference)));
            Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: reference)));
        }

        // A level transition sends the active monster in full; local activity never becomes a clock-only reference.
        source.Players[0].LevelId = 1;
        source.Tick++;
        var active = RoundTrip(cache.Project(source));
        Assert.False(active.StateUnchanged);
        model.Apply(new(Snapshot: active) { LevelScopedIdleReferences = scoped });
        Assert.Equal(source, model.Snapshot);
        Assert.False(cache.Project(source).StateUnchanged);
    }

    [Fact]
    public void ProjectionCopiesPreserveEverySchemaFieldAndUnknownFields()
    {
        var source = new Snapshot();
        foreach (var field in Snapshot.Descriptor.Fields.InFieldNumberOrder()) {
            var value = field.FieldType switch {
                FieldType.Message => Activator.CreateInstance(field.MessageType.ClrType)!,
                FieldType.Enum => Enum.ToObject(field.EnumType.ClrType, 1),
                FieldType.String => "field",
                FieldType.Bool => (object)true,
                FieldType.UInt64 => 7UL,
                FieldType.UInt32 => 7U,
                _ => throw new InvalidOperationException($"Cover new snapshot field {field.Name}."),
            };
            if (field.IsRepeated) ((IList)field.Accessor.GetValue(source)).Add(value);
            else field.Accessor.SetValue(source, value);
        }
        source.MergeFrom(new byte[] { 0xF8, 0x07, 0x25 });
        var owned = source.CloneWithoutGeometry();
        owned.LevelGeometry.Add(source.LevelGeometry.Clone());
        Assert.Equal(source, owned);
        Assert.Equal(source, source.WithGeometryForTransport(source.LevelGeometry));
        owned.Players[0].Life = 123;
        Assert.NotEqual(owned.Players[0].Life, source.Players[0].Life);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DiabloEndingBoundaryRepublishesTheBodyAndSurvivesIdleReferences(bool levelScoped)
    {
        var source = TownSnapshot();
        source.Players[0].LevelId = source.LevelGeometry[0].LevelId = NativeDiabloPresentation.Level;
        source.VictoryTriggered = true;
        var cache = new AuthoritativeSnapshotGeometryCache(levelScopedIdleReferences: levelScoped, levelScopedSnapshots: levelScoped);
        var model = new AuthoritativeClientModel();
        Snapshot Publish()
        {
            var wire = RoundTrip(cache.Project(source));
            model.Apply(new(Snapshot: wire) { LevelScopedIdleReferences = levelScoped, LevelScopedSnapshots = levelScoped });
            return wire;
        }

        var first = Publish();
        source.Tick++;
        source.NativeDiabloEndingTick = source.Tick + AuthoritativeNativeDiabloVictoryState.DeathUpdates - 1;
        var changed = Publish();
        Assert.True(changed.GeometryUnchanged);
        Assert.False(changed.StateUnchanged);
        Assert.True(changed.StateRevision > first.StateRevision);
        Assert.Equal(source.NativeDiabloEndingTick, changed.NativeDiabloEndingTick);
        Assert.Equal(source.NativeDiabloEndingTick, model.Snapshot!.NativeDiabloEndingTick);

        source.Tick++;
        var idle = Publish();
        Assert.True(idle.StateUnchanged);
        Assert.Equal(changed.StateRevision, idle.StateRevision);
        Assert.Equal(source.Tick, model.Snapshot!.Tick);
        Assert.Equal(source.NativeDiabloEndingTick, model.Snapshot.NativeDiabloEndingTick);
    }

    [Fact]
    public void AudioBaselineSurvivesLevelProjectionAndDoesNotBecomePartOfAnIdleReference()
    {
        var source = TownSnapshot();
        source.AudioBaseline = new AudioEventWatermark {
            StreamId = ByteString.CopyFrom(new byte[16]),
            ThroughSequence = 8,
        };
        var cache = new AuthoritativeSnapshotGeometryCache(
            levelScopedIdleReferences: true, levelScopedSnapshots: true);
        var first = RoundTrip(cache.Project(source));
        Assert.Equal(source.AudioBaseline, first.AudioBaseline);
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: first) { LevelScopedSnapshots = true, LevelScopedIdleReferences = true });
        Assert.Null(model.Snapshot!.AudioBaseline);

        source.AudioBaseline = null;
        source.Tick++;
        var idle = RoundTrip(cache.Project(source));
        Assert.True(idle.StateUnchanged);
        var conflicting = idle.Clone();
        conflicting.AudioBaseline = first.AudioBaseline;
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: conflicting) {
            LevelScopedSnapshots = true, LevelScopedIdleReferences = true,
        }));
        model.Apply(new(Snapshot: idle) { LevelScopedSnapshots = true, LevelScopedIdleReferences = true });
        Assert.Equal(source.Tick, model.Snapshot!.Tick);
        Assert.Null(model.Snapshot.AudioBaseline);
    }

    [Fact]
    public void IdleReferencesPublishCompleteOwnedStateAndPreserveAdmissionCounters()
    {
        var source = TownSnapshot();
        var cache = new AuthoritativeSnapshotGeometryCache();
        var first = RoundTrip(cache.Project(source));
        Assert.False(first.GeometryUnchanged);
        Assert.Equal(1UL, first.GeometryRevision);
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: first));
        var before = model.Snapshot!;
        source.Tick = 2;
        source.StateSha256 = new('b', 64);
        var wire = RoundTrip(cache.Project(source));
        Assert.True(wire.StateUnchanged);
        Assert.Empty(wire.Players);
        Assert.Empty(wire.LevelGeometry);
        model.Apply(new(Snapshot: wire));
        Assert.Equal(source, model.Snapshot);
        Assert.Equal(1UL, before.Tick);
        Assert.Equal(2UL, model.AcceptedSnapshotRevision);
        Assert.Equal(1UL, model.AcceptedSnapshotContentRevision);
        var observed = model.CompleteSnapshotObservation(wire);
        Assert.Equal(source, observed);
        observed.LevelGeometry[0].Width = 2;
        Assert.Equal(4, model.Snapshot!.LevelGeometry[0].Width);
        Assert.Equal(0UL, source.GeometryRevision);
    }

    [Fact]
    public void ChangedBodyUsesCachedGeometryAndRetainsDynamicValidationAndOwnership()
    {
        var source = TownSnapshot();
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        var first = RoundTrip(cache.Project(source));
        model.Apply(new(Snapshot: first));
        first.LevelGeometry[0].Width = 99;
        source.Tick++;
        source.Players[0].Life = 63;
        var wire = RoundTrip(cache.Project(source));
        Assert.True(wire.GeometryUnchanged);
        Assert.False(wire.StateUnchanged);
        Assert.NotEmpty(wire.Players);
        Assert.Empty(wire.LevelGeometry);
        model.Apply(new(Snapshot: wire));
        Assert.Equal(source, model.Snapshot);
        Assert.Equal(2UL, model.AcceptedSnapshotContentRevision);
        wire.Players[0].Life = 65;
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: wire)));
        Assert.Equal(63, model.Snapshot!.Players[0].Life);
        Assert.Equal(4, model.Snapshot.LevelGeometry[0].Width);
    }

    [Theory]
    [InlineData("missing-baseline")] [InlineData("geometry-zero")] [InlineData("geometry-unknown")]
    [InlineData("identity")] [InlineData("inline-geometry")] [InlineData("state-zero")]
    [InlineData("state-unknown")] [InlineData("inline-body")] [InlineData("geometry-flag")]
    [InlineData("epoch")] [InlineData("invalid-hash")]
    public void ConflictingReferencesAreRejectedBeforeChangingTheModel(string corruption)
    {
        var source = TownSnapshot();
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var wire = RoundTrip(cache.Project(source));
        switch (corruption) {
        case "missing-baseline": model = new(); break;
        case "geometry-zero": wire.GeometryRevision = 0; break;
        case "geometry-unknown": wire.GeometryRevision++; break;
        case "identity": wire.ContentManifestHash = new('e', 64); break;
        case "inline-geometry": wire.LevelGeometry.Add(new LevelGeometrySnapshot()); break;
        case "state-zero": wire.StateRevision = 0; break;
        case "state-unknown": wire.StateRevision++; break;
        case "inline-body": wire.Players.Add(new PlayerSnapshot { EntityId = 1 }); break;
        case "geometry-flag": wire.GeometryUnchanged = false; break;
        case "epoch": model.ResetTransientPresentation(); break;
        case "invalid-hash": wire.StateSha256 = "bad"; break;
        }
        var revision = model.AcceptedSnapshotRevision;
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: wire)));
        Assert.Equal(revision, model.AcceptedSnapshotRevision);
    }

    [Fact]
    public void ReferencesToActiveActionsAreRejectedAndMovingBodiesAreSentInFull()
    {
        var source = TownSnapshot();
        source.Players[0].NativeWalkPathPending = true;
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var next = RoundTrip(cache.Project(source));
        Assert.True(next.GeometryUnchanged);
        Assert.False(next.StateUnchanged);
        next.StateUnchanged = true;
        next.Players.Clear();
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: next)));
    }

    [Theory]
    [InlineData("piece")] [InlineData("door")] [InlineData("visibility")] [InlineData("identity")]
    public void GeometryChangesPublishAndValidateANewCompleteBaseline(string change)
    {
        var source = TownSnapshot();
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        source.Tick++;
        switch (change) {
        case "piece": source.LevelGeometry[0].NativePieceLayer[0] = 1; break;
        case "door": source.LevelGeometry[0].BlockedCells.Add(1); source.LevelGeometry[0].NativeVisionBlockedCells.Add(1); break;
        case "visibility": source.LevelGeometry[0].NativeVisionBlockedCells.Add(1); break;
        case "identity": source.RulesetIdentityHash = new('e', 64); break;
        }
        var next = RoundTrip(cache.Project(source));
        Assert.False(next.GeometryUnchanged);
        Assert.False(next.StateUnchanged);
        Assert.Equal(2UL, next.GeometryRevision);
        model.Apply(new(Snapshot: next));
        Assert.Equal(source, model.Snapshot);
        // A malformed full baseline must never be cached as trusted geometry.
        next.GeometryRevision++;
        next.LevelGeometry[0].BlockedCells.Add(0);
        next.LevelGeometry[0].BlockedCells.Add(0);
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: next)));
    }

    [Fact]
    public void LegacySnapshotsAndFreshEpochsReplaceReferenceState()
    {
        var source = TownSnapshot();
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var oldReference = RoundTrip(cache.Project(source));
        model.Apply(new(Snapshot: source));
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: oldReference)));
        model.ResetTransientPresentation();
        var fresh = new AuthoritativeSnapshotGeometryCache();
        source.Tick = 0;
        model.Apply(new(Snapshot: RoundTrip(fresh.Project(source))));
        model.Apply(new(Snapshot: RoundTrip(fresh.Project(source))));
        Assert.Equal(0UL, model.CurrentTick);
        Assert.Equal(source, model.Snapshot);
    }

    [Fact]
    public void StaleReferencesAreValidatedButCannotRewindTheAdmittedClock()
    {
        var source = TownSnapshot();
        source.Tick = 10;
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var stale = RoundTrip(cache.Project(source));
        stale.Tick = 9;
        model.Apply(new(Snapshot: stale));
        Assert.Equal(10UL, model.CurrentTick);
        Assert.Equal(1UL, model.AcceptedSnapshotRevision);
        stale.RandomState = 99;
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: stale)));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void DiscardedSnapshotsCannotInstallGeometryOrBodyReferences(bool geometryChanged)
    {
        var source = TownSnapshot();
        source.Tick = 10;
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var admitted = model.Snapshot!;
        var knownReference = RoundTrip(cache.Project(source));
        knownReference.Tick = 12;

        source.Tick = 9;
        source.Players[0].Life = 63;
        if (geometryChanged) source.LevelGeometry[0].NativePieceLayer[0] = 1;
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        Assert.Same(admitted, model.Snapshot);
        Assert.Equal(1UL, model.AcceptedSnapshotRevision);
        Assert.Equal(1UL, model.AcceptedSnapshotContentRevision);

        source.Tick = 11;
        var unadmittedReference = RoundTrip(cache.Project(source));
        Assert.True(unadmittedReference.StateUnchanged);
        Assert.Throws<InvalidDataException>(() => model.Apply(new(Snapshot: unadmittedReference)));
        Assert.Same(admitted, model.Snapshot);
        model.Apply(new(Snapshot: knownReference));
        Assert.Equal(12UL, model.CurrentTick);
        Assert.Equal(64, model.Snapshot!.Players[0].Life);
        Assert.Equal(0U, model.Snapshot.LevelGeometry[0].NativePieceLayer[0]);
        Assert.Equal(2UL, model.AcceptedSnapshotRevision);
        Assert.Equal(1UL, model.AcceptedSnapshotContentRevision);
    }

    [Fact]
    public void DiscardedLegacySnapshotsCannotClearAnAdmittedReferenceBaseline()
    {
        var source = TownSnapshot();
        source.Tick = 10;
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var reference = RoundTrip(cache.Project(source));
        source.Tick = 9;
        source.Players[0].Life = 63;
        model.Apply(new(Snapshot: source));
        reference.Tick = 11;
        model.Apply(new(Snapshot: reference));
        Assert.Equal(11UL, model.CurrentTick);
        Assert.Equal(64, model.Snapshot!.Players[0].Life);
        Assert.Equal(1UL, model.AcceptedSnapshotContentRevision);
    }

    [Fact]
    public void NativeSizedIdleDecodeAndAdmissionStayBelowEightKiBPerPoll()
    {
        var source = TownSnapshot(large: true);
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var payload = new Envelope { Snapshot = cache.Project(source) }.ToByteArray();
        void Poll() => model.Apply(AuthoritativeClientMessage.FromEnvelope(Envelope.Parser.ParseFrom(payload)));
        Action<int> poll = _ => Poll();
        HotPathAllocation.Warm(poll);
        var (bytes, elapsed) = HotPathAllocation.Measure(poll, 512);
        output.WriteLine($"idle reference: wire={payload.Length}, allocation={bytes / 512.0:F0} B/poll, elapsed={elapsed.TotalMilliseconds / 512:F4} ms/poll");
        Assert.InRange(bytes, 0, 512L * 8192);
        Assert.Equal(source, model.Snapshot);
    }

    [Fact]
    public void NativeSizedMovingAdmissionDoesNotCloneOrRevalidateGeometryCells()
    {
        var source = TownSnapshot(large: true);
        source.Players[0].NativeWalkPathPending = true;
        var cache = new AuthoritativeSnapshotGeometryCache();
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: RoundTrip(cache.Project(source))));
        var payload = new Envelope { Snapshot = cache.Project(source) }.ToByteArray();
        void Poll() => model.Apply(AuthoritativeClientMessage.FromEnvelope(Envelope.Parser.ParseFrom(payload)));
        Action<int> poll = _ => Poll();
        HotPathAllocation.Warm(poll);
        var bytes = HotPathAllocation.Measure(poll, 128).Bytes;
        output.WriteLine($"moving reference: wire={payload.Length}, allocation={bytes / 128.0:F0} B/poll");
        Assert.InRange(bytes, 0, 128L * 32768);
    }

    [Fact]
    public void IdlePresentationAndHeldWalkCadenceDoNotAllocatePerFrame()
    {
        var source = TownSnapshot();
        var clock = new AuthoritativePresentationClock();
        var cadence = new HeldWalkCadence();
        void Frame() { clock.Advance(source, 1d / 60, 20); cadence.Advance(1d / 60); cadence.Due(new(1, 1)); }
        Action<int> frame = _ => Frame();
        HotPathAllocation.Warm(frame);
        var bytes = HotPathAllocation.Measure(frame, 4096).Bytes;
        output.WriteLine($"idle presentation/held cadence: {bytes} B / 4096 frames");
        Assert.InRange(bytes, 0, 256);
    }

    private static Snapshot RoundTrip(Snapshot snapshot)
        => Envelope.Parser.ParseFrom(new Envelope { Snapshot = snapshot }.ToByteArray()).Snapshot;

    private static Snapshot TownSnapshot(bool large = false)
    {
        var snapshot = new Snapshot { Tick = 1, StateSha256 = new('a', 64),
            ContentManifestHash = new('c', 64), RulesetIdentityHash = new('d', 64),
            Players = { new PlayerSnapshot { EntityId = 1, Life = 64, LifeMaximum = 64, PositionX = 1, PositionY = 1 } } };
        var width = large ? 112 : 4;
        for (uint id = 0; id < (large ? 9 : 1); id++) {
            var geometry = new LevelGeometrySnapshot { LevelId = id, Width = width, Height = width };
            for (var i = 0; i < width * width; i++) {
                geometry.NativePieceLayer.Add(0);
                if (i % 2 == 0) { geometry.BlockedCells.Add(i); geometry.NativeVisionBlockedCells.Add(i); geometry.MissileBlockedCells.Add(i); }
            }
            snapshot.LevelGeometry.Add(geometry);
        }
        return snapshot;
    }
}
