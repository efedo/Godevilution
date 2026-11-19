using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeAudioPublicationTests
{
    [Fact]
    public async Task NativeObjectAudioCrossesTheLiveHostAndItsCheckpointIsUnchanged()
    {
        var plain = new NativeShrineTestFixture(5, 13);
        var audible = new NativeShrineTestFixture(5, 13);
        var hero = NativeShrineHostPublicationTests.Player(audible, 5);
        var control = NativeShrineHostPublicationTests.Player(plain, 5);
        audible.World.EnableNativeAudio();

        var streamId = ByteString.CopyFrom(new byte[16]);
        Snapshot Capture(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(
            audible.Simulation.CapturePresentationSnapshot(hero, tick), spells: audible.Spells);
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(0, Capture, _ => { },
            drain: tick => DiabloProtocolMapper.AppendNativeAudio(null, audible.World.DrainNativeAudio(hero.EntityId), streamId, tick));
        await host.ConnectAsync();

        var intent = new DiabloOperateObjectIntent(NativeShrineTestFixture.ShrineEntityId);
        Assert.True(plain.Simulation.Execute(control, intent, 1, [control]).Succeeded);
        Assert.True(audible.Simulation.Execute(hero, intent, 1, [hero]).Succeeded);

        var codec = new DiabloCohortCodec();
        string Checkpoint(NativeShrineTestFixture fixture, AuthoritativePlayerState player) => codec.Serialize(
            NativeShrineHostPublicationTests.Checkpoint(fixture, player, fixture.Simulation.CaptureSnapshot(player, 1), 5));
        Assert.Equal(Checkpoint(plain, control), Checkpoint(audible, hero));
        var before = Checkpoint(audible, hero);
        await host.PollAsync(1);
        var cue = Assert.Single(host.Model.RecentAudioEvents);
        Assert.StartsWith("sfx/OperateShrine", cue.SoundId);
        Assert.Equal(1UL, cue.Tick);
        Assert.Equal(audible.Shrine.EntityId, cue.SourceEntityId);
        Assert.Equal(AudioRecipientScope.Level, cue.Scope);
        await host.PollAsync(2);
        Assert.Single(host.Model.RecentAudioEvents);
        Assert.Equal(before, Checkpoint(audible, hero));
    }

    [Fact]
    public void AnOldReaderCanReadUnaffectedGameEventsAndSkipTheAudioFields()
    {
        var expected = new GameEvent { Healing = new HealingEvent { Amount = 64 } };
        var batch = DiabloProtocolMapper.AppendNativeAudio(new EventBatch { Tick = 4, Events = { expected } },
            [new(1, 4, "sfx/ReadBook", 5, 10, 20, 7, 7)], ByteString.CopyFrom(new byte[16]), 4)!;
        AuthoritativeEventBatchValidator.Validate(batch, 4, 7);
        Assert.Throws<InvalidDataException>(() => AuthoritativeEventBatchValidator.Validate(batch, 4, 8));

        // The legacy schema recognizes only tag 1 (tick) and tag 2 (GameEvent).
        using var reader = new CodedInputStream(batch.ToByteArray());
        Assert.Equal(8U, reader.ReadTag());
        Assert.Equal(4UL, reader.ReadUInt64());
        Assert.Equal(18U, reader.ReadTag());
        var gameplay = new GameEvent();
        reader.ReadMessage(gameplay);
        Assert.Equal(expected, gameplay);
        uint tag;
        while ((tag = reader.ReadTag()) != 0) {
            Assert.True(tag is 26 or 34);
            reader.SkipLastField();
        }
        Assert.Equal(batch, EventBatch.Parser.ParseFrom(batch.ToByteArray()));
    }
}
