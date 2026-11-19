using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class AuthoritativeAudioStreamTests
{
    [Fact]
    public void AudioBeforeAChangedFloorSnapshotIsOwnedAndAdmittedOnlyOnce()
    {
        var model = new AuthoritativeClientModel();
        ApplySnapshot(model, 10);
        var batch = Batch(11, 1, 1);
        batch.AudioEvents[0].LevelId = 5;
        var wire = EventBatch.Parser.ParseFrom(batch.ToByteArray());

        model.Apply(new AuthoritativeClientMessage(Events: wire));
        model.Apply(new AuthoritativeClientMessage(Events: wire));
        Assert.Equal("sfx/DoorOpen", Assert.Single(model.RecentAudioEvents).SoundId);
        wire.AudioEvents[0].SoundId = "sfx/DoorClose";
        Assert.Equal("sfx/DoorOpen", Assert.Single(model.RecentAudioEvents).SoundId);
        Assert.Equal(1UL, model.RecentAudioEventsEndSequence);
    }

    [Fact]
    public void RecoveryDropsHistoricalAudioAndKeepsTheSameHostHighWaterMark()
    {
        var model = new AuthoritativeClientModel();
        ApplySnapshot(model, 10);
        ApplyAudio(model, 13, 1, 5);
        model.ResetTransientPresentation();
        ApplyAudio(model, 14, 1, 6);
        Assert.Empty(model.RecentAudioEvents);
        ApplySnapshot(model, 12);
        ApplyAudio(model, 12, 1, 4);
        ApplyAudio(model, 13, 1, 5);
        Assert.Empty(model.RecentAudioEvents);
        ApplyAudio(model, 15, 1, 6);
        Assert.Equal(6UL, Assert.Single(model.RecentAudioEvents).Sequence);
        Assert.Equal(1UL, model.RecentAudioEventsStartSequence);
    }

    [Fact]
    public void FreshHostEstablishesANewStreamOnlyForLiveUpdates()
    {
        var model = new AuthoritativeClientModel();
        ApplySnapshot(model, 9);
        ApplyAudio(model, 10, 1, 41);
        model.ResetTransientPresentation();
        ApplySnapshot(model, 8);
        ApplyAudio(model, 8, 2, 1);
        Assert.Empty(model.RecentAudioEvents);
        ApplyAudio(model, 9, 2, 1);
        ApplyAudio(model, 11, 1, 42);
        Assert.Equal(1UL, Assert.Single(model.RecentAudioEvents).Sequence);
    }

    [Fact]
    public void OldEventsNeedNoAudioHeaderAndMisaddressedAudioIsRejected()
    {
        var model = new AuthoritativeClientModel();
        ApplySnapshot(model, 10);
        model.Apply(new AuthoritativeClientMessage(Events: new EventBatch {
            Tick = 11, Events = { new GameEvent { Damage = new DamageEvent { Amount = 5 } } },
        }));
        Assert.Single(model.RecentEvents);
        Assert.Empty(model.RecentAudioEvents);
        var misaddressed = Batch(11, 1, 1);
        misaddressed.AudioEvents[0].Scope = AudioRecipientScope.Participant;
        misaddressed.AudioEvents[0].RecipientEntityId = 8;
        Assert.Throws<InvalidDataException>(() => model.Apply(new AuthoritativeClientMessage(Events: misaddressed)));
    }

    private static EventBatch Batch(ulong tick, byte stream, ulong sequence) => new() {
        Tick = tick, AudioStreamId = ByteString.CopyFrom(Enumerable.Repeat(stream, 16).ToArray()),
        AudioEvents = { new AuthoritativeAudioEvent {
            Tick = tick, Sequence = sequence, Scope = AudioRecipientScope.Level,
            SourceEntityId = 70, PositionX = 30, PositionY = 31, SoundId = "sfx/DoorOpen",
        } },
    };

    private static void ApplyAudio(AuthoritativeClientModel model, ulong tick, byte stream, ulong sequence)
        => model.Apply(new AuthoritativeClientMessage(Events: Batch(tick, stream, sequence)));

    private static void ApplySnapshot(AuthoritativeClientModel model, ulong tick)
        => model.Apply(new AuthoritativeClientMessage(Snapshot: new Snapshot {
            Tick = tick, Players = { new PlayerSnapshot { EntityId = 7 } },
        }));
}
