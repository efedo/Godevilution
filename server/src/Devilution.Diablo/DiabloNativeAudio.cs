namespace Devilution.Diablo;

public readonly record struct DiabloNativeAudioCue(
    ulong Sequence, ulong Tick, string SoundId, uint LevelId, int X, int Y, uint SourceId, uint RecipientId);

/** Transient presentation output. No queue or sequence is captured by saves or replay hashes. */
internal sealed class DiabloNativeAudio
{
    private const int MaximumPendingPerParticipant = 256;
    private readonly Dictionary<uint, Queue<DiabloNativeAudioCue>> pending = new();
    private IReadOnlyList<AuthoritativePlayerState>? audience;
    private ulong tick;
    internal ulong Sequence { get; private set; }
    private ulong dialogueTick;
    private readonly HashSet<(uint Recipient, uint Source, int Message)> dialogueKeys = [];
    private readonly List<(ulong Tick, string Sound, AuthoritativePlayerState Player, uint Level)> delayed = [];

    internal Scope Begin(ulong update, IReadOnlyList<AuthoritativePlayerState> players)
    {
        var scope = new Scope(this, tick, audience);
        tick = update;
        audience = players;
        for (var i = 0; i < delayed.Count;) {
            var cue = delayed[i];
            if (cue.Player.LevelId != cue.Level) {
                delayed.RemoveAt(i);
                continue;
            }
            if (cue.Tick > update) {
                i++;
                continue;
            }
            if (players.Contains(cue.Player)) {
                Emit("sfx/" + cue.Sound, cue.Level, cue.Player.PositionX, cue.Player.PositionY,
                    cue.Player.EntityId, cue.Player.EntityId);
                delayed.RemoveAt(i);
            } else {
                i++;
            }
        }
        return scope;
    }

    internal bool IsNewDialogue(uint recipient, uint source, int message)
    {
        if (dialogueTick != tick) {
            dialogueTick = tick;
            dialogueKeys.Clear();
        }
        return dialogueKeys.Add((recipient, source, message));
    }

    internal void ScheduleLocal(string? sound, AuthoritativePlayerState player, ulong delay)
    {
        if (audience is not null && sound is not (null or "" or "None"))
            delayed.Add((tick + delay, sound, player, player.LevelId));
    }

    internal void Emit(string soundId, uint level, int x, int y, uint sourceId, uint recipientId = 0)
    {
        if (audience is null || sourceId == 0)
            return;

        var cue = new DiabloNativeAudioCue(++Sequence, tick, soundId, level, x, y, sourceId, recipientId);
        lock (pending) {
            foreach (var player in audience) {
                if (player.EntityId == 0 || player.LevelId != level
                    || recipientId != 0 && recipientId != player.EntityId)
                    continue;

                if (!pending.TryGetValue(player.EntityId, out var queue))
                    pending.Add(player.EntityId, queue = new Queue<DiabloNativeAudioCue>());
                if (queue.Count == MaximumPendingPerParticipant)
                    queue.Dequeue();
                queue.Enqueue(cue);
            }
        }
    }

    internal void Clear()
    {
        lock (pending)
            pending.Clear();
        delayed.Clear();
        dialogueKeys.Clear();
    }

    internal DiabloNativeAudioCue[] Drain(uint participant)
    {
        lock (pending)
            return pending.Remove(participant, out var queue) ? queue.ToArray() : [];
    }

    internal readonly record struct Scope(DiabloNativeAudio Owner, ulong PreviousTick,
        IReadOnlyList<AuthoritativePlayerState>? PreviousAudience) : IDisposable
    {
        public void Dispose()
        {
            Owner.tick = PreviousTick;
            Owner.audience = PreviousAudience;
        }
    }
}

public sealed partial class DiabloWorldState
{
    internal DiabloNativeAudio? NativeAudio { get; private set; }

    public void EnableNativeAudio() => NativeAudio ??= new();

    public ulong NativeAudioSequence => NativeAudio?.Sequence ?? 0;

    public DiabloNativeAudioCue[] DrainNativeAudio(uint entityId) => NativeAudio?.Drain(entityId) ?? [];

    internal void PlayNativeEffect(string? effect, uint level, int x, int y, uint source, uint recipient = 0)
    {
        if (NativeAudio is { } audio && effect is not (null or "" or "None"))
            audio.Emit("sfx/" + effect, level, x, y, source, recipient);
    }

    /** Native AddMissile uses the cast sound in misdat; Acid consumes its existing variant roll at its caller. */
    internal void AddGameplayProjectile(uint entityId, AuthoritativeProjectile projectile)
    {
        Projectiles.Add(entityId, projectile);
        if (NativeAudio is not null && NativeMissileSoundIdentity(projectile) is { } nativeId && nativeId != "Acid")
            PlayNativeProjectileEffect(projectile, nativeId, impact: false);
    }

    internal void PlayNativeProjectileImpact(AuthoritativeProjectile projectile)
    {
        if (NativeAudio is not null && NativeMissileSoundIdentity(projectile) is { } nativeId)
            PlayNativeProjectileEffect(projectile, nativeId, impact: true);
    }

    private void PlayNativeProjectileEffect(AuthoritativeProjectile projectile, string nativeId, bool impact)
        => PlayNativeEffect(DiabloNativeAudioCatalog.Missile(nativeId, impact), projectile.LevelId,
            projectile.PositionX, projectile.PositionY, projectile.SourceEntityId);

    private static string? NativeMissileSoundIdentity(AuthoritativeProjectile projectile)
        => projectile.NativeMissileId ?? (projectile.Behavior switch {
            AuthoritativeProjectileBehavior.Lightning => "LightningControl",
            AuthoritativeProjectileBehavior.LightningSegment => "Lightning",
            AuthoritativeProjectileBehavior.FireWallSegment => "FireWall",
            AuthoritativeProjectileBehavior.FlameWaveController => "FlameWave",
            AuthoritativeProjectileBehavior.FlameWaveSegment => "FlameWave",
            AuthoritativeProjectileBehavior.InfernoController => "InfernoControl",
            AuthoritativeProjectileBehavior.InfernoSegment => "Inferno",
            AuthoritativeProjectileBehavior.NovaController => "Nova",
            AuthoritativeProjectileBehavior.ApocalypseBoom => "ApocalypseBoom",
            AuthoritativeProjectileBehavior.ChainLightningController => "ChainLightning",
            AuthoritativeProjectileBehavior.ChainLightningBolt => "LightningControl",
            AuthoritativeProjectileBehavior.GuardianController => "Guardian",
            AuthoritativeProjectileBehavior.Acid or AuthoritativeProjectileBehavior.AcidPuddle
                or AuthoritativeProjectileBehavior.ChargedBolt or AuthoritativeProjectileBehavior.Firebolt
                or AuthoritativeProjectileBehavior.Fireball or AuthoritativeProjectileBehavior.HolyBolt
                or AuthoritativeProjectileBehavior.FlashBottom or AuthoritativeProjectileBehavior.Phasing
                or AuthoritativeProjectileBehavior.BloodStar or AuthoritativeProjectileBehavior.BoneSpirit
                or AuthoritativeProjectileBehavior.NovaBall
                or AuthoritativeProjectileBehavior.StoneCurse or AuthoritativeProjectileBehavior.Infravision
                or AuthoritativeProjectileBehavior.Elemental or AuthoritativeProjectileBehavior.Etherealize
                or AuthoritativeProjectileBehavior.Teleport => projectile.Behavior.ToString(),
            _ => null,
        });

    internal void PlayNativeEffect(string effect, AuthoritativeWorldObject obj)
        => PlayNativeEffect(effect, obj.LevelId, obj.PositionX, obj.PositionY, obj.EntityId);

    internal void PlayNativeEffect(string? effect, AuthoritativePlayerState player, bool local = false)
        => PlayNativeEffect(effect, player.LevelId, player.PositionX, player.PositionY, player.EntityId,
            local ? player.EntityId : 0);

    internal void PlayNativeLevelUp(AuthoritativePlayerState player, uint previousLevel)
    {
        if (NativeAudio is null)
            return;
        // Native Player::advanceLevel plays these cues for the leveling participant.
        for (var level = previousLevel; level < player.CharacterLevel; level++) {
            PlayNativeEffect("ItemArmor", player, local: true);
            PlayNativeEffect("ItemSign", player, local: true);
        }
    }

    internal void PlayNativeMonsterSound(AuthoritativeCombatTarget target, string action, int choice)
    {
        if (NativeAudio is { } audio && target.NativeInitialization is { } native)
            audio.Emit(FormattableString.Invariant($"monster/{native.Binding.NativeTypeId}/{action}/{choice + 1}"),
                target.LevelId, target.PositionX, target.PositionY, target.EntityId);
    }
}
