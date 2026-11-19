using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeWorldAudioPlaybackTests
{
    private const uint Hero = 7;
    private static readonly ClientPresentationPosition Listener = new(20.7, 19.2);

    [Theory]
    [InlineData("sfx/Swing2", false)]
    [InlineData("sfx/Warrior69b", false)]
    [InlineData("sfx/ItemSword", false)]
    [InlineData("sfx/WarriorDeath", false)]
    [InlineData("monster/52/attack/2", false)]
    [InlineData("monster/52/hit/1", false)]
    [InlineData("monster/52/death/2", false)]
    [InlineData("monster/52/special/1", false)]
    [InlineData("sfx/CastFire", false)]
    [InlineData("sfx/SpellLightningHit", false)]
    [InlineData("sfx/DoorClose", false)]
    [InlineData("sfx/BarrelExpload", false)]
    [InlineData("sfx/ItemArmorFlip", false)]
    [InlineData("sfx/GrabItem", true)]
    [InlineData("sfx/ItemGold", true)]
    [InlineData("sfx/ItemPotion", true)]
    [InlineData("sfx/ItemScroll", true)]
    [InlineData("sfx/ItemSign", true)]
    [InlineData("sfx/Cain1", true)]
    [InlineData("sfx/DiabloGreeting", true)]
    [InlineData("sfx/Walk", false)]
    public void BindsEachNativeCueWithoutChoosingAnotherVariant(string id, bool centered)
    {
        var playback = new NativeWorldAudioPlayback();
        var output = new Output();
        var model = Joined();
        var cue = Cue(id, 11, 1, centered);
        var batch = Batch(11, cue);
        model.Apply(new AuthoritativeClientMessage(Events: batch));
        SnapshotAt(model, 11);
        playback.Apply(model, Listener, true, output);
        model.Apply(new AuthoritativeClientMessage(Events: batch));
        playback.Apply(model, Listener, true, output);

        var played = Assert.Single(output.Started);
        Assert.Equal(id, played.Id);
        Assert.Equal<NativeSoundTiles?>(centered ? null : new(21, 19, 23, 20), played.Tiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativePickupsUseOnlyTheAdmittedCueAndRespectTheCurrentPreference(bool enabled)
    {
        var model = new AuthoritativeClientModel();
        var audio = ByteString.CopyFrom(new byte[16]);
        model.Apply(new(Snapshot: new Snapshot {
            Tick = 10,
            Players = { new PlayerSnapshot { EntityId = Hero, LevelId = 5 } },
            AudioBaseline = new() { StreamId = audio },
        }));
        Assert.True(model.HasAuthoritativeAudio);
        var floor = new Snapshot { WorldItems = {
            new WorldItemSnapshot { EntityId = 21, State = new() { NativeCursorGraphic = 32 } },
        } };
        Assert.Null(NativeInterfaceAudio.WorldPickupFallback(
            new Command { PickupWorldItemRequested = new() { ItemEntityId = 21 } }, floor, model.HasAuthoritativeAudio));

        // The host publishes GrabItem for both inventory and belt auto-placement.
        model.Apply(new(Events: Batch(11, Cue("sfx/GrabItem", 11, 1, true))));
        model.Apply(new(Events: Batch(12, Cue("sfx/GrabItem", 12, 2, true), Cue("sfx/ItemGold", 12, 3, true))));
        SnapshotAt(model, 12);
        var output = new Output();
        var playback = new NativeWorldAudioPlayback();
        playback.Apply(model, Listener, true, output, itemPickupSound: enabled);
        playback.Apply(model, Listener, true, output, itemPickupSound: true);
        Assert.Equal(enabled ? new[] { "sfx/GrabItem", "sfx/GrabItem", "sfx/ItemGold" } : ["sfx/ItemGold"],
            output.Started.Select(cue => cue.Id));
    }

    [Fact]
    public void PrivatePositionalEffectsRetainNativePanAndAttenuation()
    {
        var cue = Cue("sfx/OperateFountain", 11, 1, true);
        var tiles = NativeWorldAudioPlayback.SoundPosition(cue, Listener);
        Assert.Equal<NativeSoundTiles?>(new(21, 19, 23, 20), tiles);
        Assert.True(NativeAudioPosition.TryCalculate(tiles!.Value, out var position));
        Assert.Equal(new NativeAudioPosition(256, -128), position);
    }

    [Theory]
    [InlineData("sfx/ButcherGreeting")]
    [InlineData("sfx/DiabloDeath")]
    public void NativeBossPlaySfxIsCenteredEvenWhenDeliveredToALevel(string id)
        => Assert.Null(NativeWorldAudioPlayback.SoundPosition(Cue(id, 11, 1, false), Listener));

    [Fact]
    public void NarrationWaitsForItsAuthoritativeDueTickAndTheNewFloor()
    {
        var playback = new NativeWorldAudioPlayback();
        var output = new Output();
        var model = Joined(0);
        playback.Apply(model, Listener, true, output);
        var line = Cue("sfx/DiabloGreeting", 50, 1, true);
        line.LevelId = 16;
        model.Apply(new AuthoritativeClientMessage(Events: Batch(50, line)));
        SnapshotAt(model, 49, 16);
        playback.Apply(model, Listener, true, output);
        Assert.Empty(output.Started);
        Assert.Equal(1, output.WorldStops);
        SnapshotAt(model, 50, 16);
        playback.Apply(model, Listener, true, output);
        Assert.Equal("sfx/DiabloGreeting", Assert.Single(output.Started).Id);
    }

    [Fact]
    public void DismissalStopsSpeechAndCancelsOnlyAlreadyQueuedSpeech()
    {
        var playback = new NativeWorldAudioPlayback();
        var output = new Output { Streamed = "sfx/Cain1" };
        var model = Joined();
        playback.Apply(model, Listener, true, output);
        model.Apply(new AuthoritativeClientMessage(Events: Batch(11,
            Cue("sfx/Cain1", 11, 1, true), Cue("sfx/ItemPotion", 11, 2, true))));
        playback.Apply(model, Listener, true, output);
        Assert.Empty(output.Started);
        playback.DismissSpeech(model, output);
        Assert.Equal(1, output.SpeechStops);
        SnapshotAt(model, 11);
        playback.Apply(model, Listener, true, output);
        Assert.Equal("sfx/ItemPotion", Assert.Single(output.Started).Id);

        model.Apply(new AuthoritativeClientMessage(Events: Batch(12, Cue("sfx/Cain1", 12, 3, true))));
        SnapshotAt(model, 12);
        playback.Apply(model, Listener, true, output);
        Assert.Equal("sfx/Cain1", output.Started[^1].Id);
        playback.DismissSpeech(model, output);
        Assert.Equal(2, output.SpeechStops);
    }

    [Fact]
    public void RecoveryStopsTheOldStreamAndNeverPlaysRestoreHistoryOrPrediction()
    {
        var playback = new NativeWorldAudioPlayback();
        var output = new Output();
        var model = Joined();
        model.TrackPredictedMove(1, 1, 0);
        playback.Apply(model, Listener, true, output);
        Assert.Empty(output.Started);
        model.Apply(new AuthoritativeClientMessage(Events: Batch(11, Cue("sfx/Cain1", 11, 1, true))));
        SnapshotAt(model, 11);
        playback.Apply(model, Listener, true, output);
        Assert.Single(output.Started);

        model.ResetTransientPresentation();
        SnapshotAt(model, 10);
        model.Apply(new AuthoritativeClientMessage(Events: Batch(10, Cue("sfx/Walk", 10, 2, false))));
        model.Apply(new AuthoritativeClientMessage(Events: Batch(11, Cue("sfx/Cain1", 11, 1, true))));
        SnapshotAt(model, 11);
        playback.Apply(model, Listener, true, output);
        Assert.Equal(1, output.WorldStops);
        Assert.Single(output.Started);
        model.Apply(new AuthoritativeClientMessage(Events: Batch(12, Cue("sfx/Walk", 12, 3, false))));
        SnapshotAt(model, 12);
        playback.Apply(model, Listener, true, output);
        Assert.Equal("sfx/Walk", output.Started[^1].Id);
        Assert.Equal(2, output.Started.Count);
    }

    [Fact]
    public void MutedWorldDiscardsBacklogAndClosingTheStoreStopsItsSpeech()
    {
        var playback = new NativeWorldAudioPlayback();
        var output = new Output();
        var model = Joined();
        SnapshotAt(model, 11, store: 1);
        playback.Apply(model, Listener, true, output);
        SnapshotAt(model, 12);
        playback.Apply(model, Listener, true, output);
        Assert.Equal(1, output.SpeechStops);

        model.Apply(new AuthoritativeClientMessage(Events: Batch(13, Cue("sfx/DoorClose", 13, 1, false))));
        SnapshotAt(model, 13);
        playback.Apply(model, Listener, false, output);
        Assert.Equal(1, output.WorldStops);
        playback.Apply(model, Listener, true, output);
        Assert.Empty(output.Started);
    }

    [Fact]
    public void OnlyAnAvailableEquivalentReplacesTheLegacyDamageSound()
    {
        var output = new Output();
        var model = Joined();
        var matching = Cue("monster/52/hit/1", 11, 1, false);
        matching.SourceEntityId = 8;
        var batch = Batch(11, matching);
        batch.Events.Add(new GameEvent { Damage = new() { SourceEntityId = Hero, TargetEntityId = 8, Amount = 4 } });
        batch.Events.Add(new GameEvent { Damage = new() { SourceEntityId = 9, TargetEntityId = 10, Amount = 6 } });
        model.Apply(new AuthoritativeClientMessage(Events: batch));
        SnapshotAt(model, 11);

        Assert.True(NativeWorldAudioPlayback.UsesNativeFeedback(model, 0, output));
        Assert.False(NativeWorldAudioPlayback.UsesNativeFeedback(model, 1, output));
        output.Missing = matching.SoundId;
        Assert.False(NativeWorldAudioPlayback.UsesNativeFeedback(model, 0, output));
        model.Apply(new AuthoritativeClientMessage(Events: new EventBatch { Tick = 12, Events = { batch.Events[0] } }));
        Assert.False(NativeWorldAudioPlayback.UsesNativeFeedback(model, 2, output));
    }

    [Fact]
    public void EarlierNativeHealingCueMatchesItsAdmittedCastEffect()
    {
        var output = new Output();
        var model = Joined();
        var cast = Cue("sfx/CastHealing", 11, 1, false);
        model.Apply(new AuthoritativeClientMessage(Events: Batch(11, cast)));
        var healing = new EventBatch { Tick = 13, Events = {
            new GameEvent { Healing = new HealingEvent { TargetEntityId = Hero, AmountQ6 = 64 } },
        } };
        model.Apply(new AuthoritativeClientMessage(Events: healing));
        SnapshotAt(model, 13, action: new PlayerActionSnapshot {
            Kind = PlayerActionKind.Cast, StartedAtTick = 11, EffectTick = 13, ReadyTick = 13,
            EndTick = 14, EffectApplied = true, Cast = new CastRequested { SpellId = 2 },
        });
        Assert.True(NativeWorldAudioPlayback.UsesNativeFeedback(model, 0, output));
    }

    [Fact]
    public void FirstGenericFeedbackAfterReconnectKeepsItsNextSequence()
    {
        var model = Joined();
        GameEvent Heal() => new() { Healing = new() { TargetEntityId = Hero, AmountQ6 = 64 } };
        model.Apply(new AuthoritativeClientMessage(Events: new EventBatch { Tick = 11, Events = { Heal(), Heal() } }));
        var nextToPresent = model.RecentEventsEndSequence;
        model.ResetTransientPresentation();
        SnapshotAt(model, 20);
        model.Apply(new AuthoritativeClientMessage(Events: new EventBatch { Tick = 21, Events = { Heal() } }));
        SnapshotAt(model, 21);

        var firstIndex = checked((int)(nextToPresent - model.RecentEventsStartSequence));
        Assert.Equal(0, firstIndex);
        Assert.Equal(21UL, model.RecentEventAudioAt(firstIndex).Tick);
        Assert.True(model.CanPlayEventAudio(21));
        Assert.False(NativeWorldAudioPlayback.UsesNativeFeedback(model, firstIndex, new Output()));
    }

    [Theory]
    [InlineData(34u, 13UL)]
    [InlineData(34u, 16UL)]
    [InlineData(77u, 16UL)]
    public void HealOtherMatchesAfterTheCasterHasReturnedToStand(uint spellId, ulong drainTick)
    {
        const uint caster = 8;
        var model = Joined();
        var output = new Output();
        var cast = Cue("sfx/CastHealing", 11, 1, false);
        cast.SourceEntityId = caster;
        model.Apply(new AuthoritativeClientMessage(Events: Batch(11, cast)));
        SnapshotAt(model, 11, other: new PlayerSnapshot {
            EntityId = caster, LevelId = 5, PositionX = 21, PositionY = 19,
            CombatMode = PlayerCombatMode.Spell, CombatModeEndTick = 14,
            CurrentAction = new() {
                Kind = PlayerActionKind.Cast, StartedAtTick = 11, EffectTick = 13, ReadyTick = 13, EndTick = 14,
                TargetEntityId = Hero, Cast = new CastRequested { SpellId = spellId, TargetEntityId = Hero },
            },
        });
        model.Apply(new AuthoritativeClientMessage(Events: new EventBatch { Tick = drainTick, Events = {
            new GameEvent { Healing = new() { TargetEntityId = Hero, AmountQ6 = 64 } },
            new GameEvent { Healing = new() { TargetEntityId = caster, AmountQ6 = 64 } },
        } }));
        model.Apply(new AuthoritativeClientMessage(Events: new EventBatch { Tick = drainTick + 1, Events = {
            new GameEvent { Healing = new() { TargetEntityId = Hero, AmountQ6 = 64 } },
        } }));
        SnapshotAt(model, drainTick + 1, other: new PlayerSnapshot { EntityId = caster, LevelId = 5, PositionX = 21, PositionY = 19 });

        Assert.Null(model.Snapshot!.Players[1].CurrentAction);
        Assert.True(NativeWorldAudioPlayback.UsesNativeFeedback(model, 0, output));
        Assert.False(NativeWorldAudioPlayback.UsesNativeFeedback(model, 1, output));
        Assert.False(NativeWorldAudioPlayback.UsesNativeFeedback(model, 2, output));
        output.Missing = cast.SoundId;
        Assert.False(NativeWorldAudioPlayback.UsesNativeFeedback(model, 0, output));
    }

    private static AuthoritativeClientModel Joined(uint level = 5)
    {
        var model = new AuthoritativeClientModel();
        SnapshotAt(model, 10, level);
        return model;
    }

    private static void SnapshotAt(AuthoritativeClientModel model, ulong tick, uint level = 5,
        uint store = 0, PlayerActionSnapshot? action = null, PlayerSnapshot? other = null)
    {
        var snapshot = new Snapshot {
            Tick = tick, ActiveStore = store == 0 ? null : new StoreSnapshot { StoreId = store },
            Players = { new PlayerSnapshot {
                EntityId = Hero, LevelId = level, PositionX = 20, PositionY = 19,
                ActiveStoreId = store, CurrentAction = action,
                CombatMode = action is null ? PlayerCombatMode.Stand : PlayerCombatMode.Spell,
                CombatModeEndTick = action?.EndTick ?? 0,
            } },
        };
        if (other is not null)
            snapshot.Players.Add(other);
        model.Apply(new AuthoritativeClientMessage(Snapshot: snapshot));
    }

    private static AuthoritativeAudioEvent Cue(string id, ulong tick, ulong sequence, bool local) => new() {
        Tick = tick, Sequence = sequence, SoundId = id, LevelId = 5, SourceEntityId = Hero,
        PositionX = 23, PositionY = 20,
        Scope = local ? AudioRecipientScope.Participant : AudioRecipientScope.Level,
        RecipientEntityId = local ? Hero : 0U,
    };

    private static EventBatch Batch(ulong tick, params AuthoritativeAudioEvent[] cues) => new() {
        Tick = tick, AudioStreamId = ByteString.CopyFrom(new byte[16]), AudioEvents = { cues },
    };

    private sealed class Output : INativeWorldAudioOutput
    {
        public string? Missing { get; set; }
        public string? Streamed { get; set; }
        public List<(string Id, NativeSoundTiles? Tiles)> Started { get; } = [];
        public int WorldStops { get; private set; }
        public int SpeechStops { get; private set; }

        public NativeAudioClip? FindWorldClip(string id) => id == Missing ? null
            : new NativeAudioClip(id, id == Streamed ? NativeSoundFlags.Stream : NativeSoundFlags.None, "fixture");
        public bool PlayEffect(string id, NativeSoundTiles? tiles = null, bool singleVoice = false)
        {
            Started.Add((id, tiles));
            return true;
        }
        public void StopEffects() => WorldStops++;
        public void StopSpeech() => SpeechStops++;
    }
}
