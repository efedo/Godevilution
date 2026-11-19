using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal interface INativeWorldAudioOutput
{
    NativeAudioClip? FindWorldClip(string id);
    bool PlayEffect(string id, NativeSoundTiles? tiles = null, bool singleVoice = false);
    void StopEffects();
    void StopSpeech();
}

/** B2 owns sound choices and delays. Playback consumes each cue at an admitted world boundary. */
internal sealed class NativeWorldAudioPlayback
{
    private AuthoritativeClientModel? model;
    private ulong epoch;
    private (uint Entity, uint Level)? activeWorld;
    private uint activeStore;
    private ulong nextEvent;
    private ulong dismissedSpeechBefore;

    public void Apply(AuthoritativeClientModel admitted, ClientPresentationPosition listener,
        bool enabled, INativeWorldAudioOutput output)
    {
        Bind(admitted, output);
        if (!enabled || admitted.Snapshot is not { Players.Count: > 0 } snapshot) {
            if (activeWorld is not null) output.StopEffects();
            activeWorld = null;
            nextEvent = admitted.RecentAudioEventsEndSequence;
            return;
        }

        var player = snapshot.Players[0];
        var world = (player.EntityId, player.LevelId);
        if (activeWorld is not null && activeWorld != world)
            output.StopEffects();
        else if (activeWorld == world && activeStore != 0 && player.ActiveStoreId != activeStore)
            output.StopSpeech();
        activeWorld = world;
        activeStore = player.ActiveStoreId;

        var start = admitted.RecentAudioEventsStartSequence;
        nextEvent = Math.Max(nextEvent, start);
        while (nextEvent < admitted.RecentAudioEventsEndSequence) {
            var cue = admitted.RecentAudioEvents[checked((int)(nextEvent - start))];
            // Audio can arrive ahead of the paired snapshot, including on a level change.
            if (cue.Tick > snapshot.Tick)
                break;
            var dismissed = nextEvent++ < dismissedSpeechBefore;
            if (!IsAddressedTo(cue, player) || !admitted.CanPlayEventAudio(cue.Tick)
                || output.FindWorldClip(cue.SoundId) is not { } clip
                || dismissed && cue.Scope == AudioRecipientScope.Participant && (clip.Flags & NativeSoundFlags.Stream) != 0)
                continue;

            output.PlayEffect(cue.SoundId, SoundPosition(cue, listener));
        }
    }

    public void DismissSpeech(AuthoritativeClientModel admitted, INativeWorldAudioOutput output)
    {
        Bind(admitted, output);
        dismissedSpeechBefore = admitted.RecentAudioEventsEndSequence;
        output.StopSpeech();
    }

    private void Bind(AuthoritativeClientModel admitted, INativeWorldAudioOutput output)
    {
        if (ReferenceEquals(model, admitted) && epoch == admitted.AudioEpoch)
            return;
        if (activeWorld is not null)
            output.StopEffects();
        model = admitted;
        epoch = admitted.AudioEpoch;
        activeWorld = null;
        nextEvent = admitted.RecentAudioEventsStartSequence;
        dismissedSpeechBefore = 0;
    }

    /** PlaySfxLoc uses the listener tile. PlaySFX dialogue, inventory and narration are centered. */
    internal static NativeSoundTiles? SoundPosition(AuthoritativeAudioEvent cue, ClientPresentationPosition listener)
        => cue.SoundId is "sfx/ButcherGreeting" or "sfx/DiabloDeath"
            || cue.Scope == AudioRecipientScope.Participant && cue.SoundId is not ("sfx/OperateFountain" or "sfx/SpellRepair")
            ? null
            : new NativeSoundTiles((int)Math.Round(listener.X, MidpointRounding.AwayFromZero),
                (int)Math.Round(listener.Y, MidpointRounding.AwayFromZero), cue.PositionX, cue.PositionY);

    public static bool UsesNativeFeedback(AuthoritativeClientModel model, int eventIndex, INativeWorldAudioOutput output)
    {
        var timing = model.RecentEventAudioAt(eventIndex);
        var feedback = model.RecentEvents[eventIndex];
        if (model.Snapshot is not { Players.Count: > 0 } snapshot)
            return false;

        var player = snapshot.Players[0];
        foreach (var cue in model.RecentAudioEvents) {
            if (!IsAddressedTo(cue, player) || cue.Tick > timing.Tick)
                continue;
            if (feedback.Damage is { } damage && timing.Includes(cue.Sequence)
                && IsDamageSound(cue, damage, output))
                return true;
            if (feedback.Healing is { } healing && IsHealingSound(cue, healing, timing, snapshot)
                && output.FindWorldClip(cue.SoundId) is not null)
                return true;
        }
        return false;
    }

    private static bool IsAddressedTo(AuthoritativeAudioEvent cue, PlayerSnapshot player)
        => cue.LevelId == player.LevelId
            && (cue.Scope != AudioRecipientScope.Participant || cue.RecipientEntityId == player.EntityId);

    private static bool IsDamageSound(AuthoritativeAudioEvent cue, DamageEvent damage, INativeWorldAudioOutput output)
    {
        if (cue.SourceEntityId != damage.SourceEntityId && cue.SourceEntityId != damage.TargetEntityId)
            return false;
        if (output.FindWorldClip(cue.SoundId) is not { } clip)
            return false;

        if (cue.SoundId.StartsWith("monster/", StringComparison.Ordinal))
            return true;
        const NativeSoundFlags heroVoices = NativeSoundFlags.Warrior | NativeSoundFlags.Rogue
            | NativeSoundFlags.Sorcerer | NativeSoundFlags.Monk;
        if (cue.SourceEntityId == damage.TargetEntityId && cue.Scope == AudioRecipientScope.Level
            && ((clip.Flags & heroVoices) != 0 || cue.SoundId == "sfx/WarriorDeath"))
            return true;
        return cue.SoundId is "sfx/Swing" or "sfx/Swing2" or "sfx/ShootBow" or "sfx/ShootBow2"
            or "sfx/SpellFireHit" or "sfx/SpellLightningHit" or "sfx/SpellBloodStarHit"
            or "sfx/SpellBoneSpiritHit" or "sfx/BarrelExpload";
    }

    private static bool IsHealingSound(AuthoritativeAudioEvent cue, HealingEvent healing,
        AuthoritativeEventAudioTiming timing, Snapshot snapshot)
    {
        if (cue.SoundId is not ("sfx/CastHealing" or "sfx/SpellResurrect" or "sfx/ItemPotion"))
            return false;
        if (timing.Includes(cue.Sequence) && cue.SourceEntityId == healing.TargetEntityId)
            return true;
        // A native cast cue precedes its effect. The admitted action ties the cue to this heal.
        foreach (var caster in snapshot.Players) {
            if (caster.EntityId == cue.SourceEntityId && caster.CurrentAction is { Kind: PlayerActionKind.Cast } cast
                && cast.StartedAtTick == cue.Tick && cast.EffectTick <= timing.Tick
                && (cast.TargetEntityId == healing.TargetEntityId
                    || cast.TargetEntityId == 0 && caster.EntityId == healing.TargetEntityId))
                return true;
        }
        return false;
    }
}
