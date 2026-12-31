using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** The HeroSpeech lines an interface action of the local player triggers; the value is the clip number in sounds.tsv. */
internal enum NativeHeroSpeech
{
    ICantUseThisYet = 13,
    IHaveNoRoom = 15,
    WhereWouldIPutThis = 16,
    ICantCastThatHere = 27,
    ICantCastThatYet = 28,
    ThatDidntDoAnything = 29,
    IDontHaveASpellReady = 34,
    NotEnoughMana = 35,
    ICantDoThat = 37,
    NowThatsOneBigMushroom = 95,
}

/** One line to play. Specific is SaySpecific: no random variant, and nothing while the same clip still plays. */
internal readonly record struct NativeHeroLine(NativeHeroSpeech Speech, bool Specific = false, int DelayTicks = 0);

/**
 * Player::Say and SaySpecific (players.cpp) with GetHeroSound's class tables, for lines the client decides itself.
 * The host plays the lines its rules decide (a full inventory on pickup, quests, level entries).
 */
internal static class NativeHeroSpeechCatalog
{
    private const int SpeechDelay = 10;
    private const int Mushroom = 17, FungalTome = 19; // IDI_MUSHROOM and IDI_FUNGALTM
    private static readonly string[] ClassPrefixes = ["Warrior", "Rogue", "Sorceror"];

    /** The clips Say picks from at random (RndSFX); one entry for a line without variants, none for another class. */
    internal static IReadOnlyList<string> Clips(uint classId, NativeHeroSpeech speech)
    {
        if (classId >= ClassPrefixes.Length) return [];
        var id = $"sfx/{ClassPrefixes[classId]}{(int)speech}";
        // RndSFX lists Warrior14, 15 and 16; of the other classes only the 14th line, which the host plays.
        return classId == 0 && speech is NativeHeroSpeech.IHaveNoRoom or NativeHeroSpeech.WhereWouldIPutThis
            ? [id, id + "b", id + "c"] : [id];
    }

    /** The clip for one line; roll is a random number used only when Say has variants. */
    internal static string? Clip(uint classId, NativeHeroLine line, int roll)
    {
        var clips = Clips(classId, line.Speech);
        return clips.Count == 0 ? null : line.Specific ? clips[0] : clips[(roll & int.MaxValue) % clips.Count];
    }

    /**
     * UseInvItem and UseStashItem up to CanUseItem: the mushroom and the tome only speak, and an item whose
     * requirements are not met is refused. Null lets the use go on.
     */
    internal static NativeHeroLine? RefusedUse(ItemStateSnapshot item) => item.ItemIndex switch {
        Mushroom => new(NativeHeroSpeech.NowThatsOneBigMushroom, DelayTicks: SpeechDelay),
        FungalTome => new(NativeHeroSpeech.ThatDidntDoAnything, DelayTicks: SpeechDelay),
        _ => NativeItemRules.IsUsable(item) && !item.StatFlag ? new(NativeHeroSpeech.ICantUseThisYet) : null,
    };

    /** The fungal tome also plays ItemBook. */
    internal static bool PlaysBookSound(ItemStateSnapshot item) => item.ItemIndex == FungalTome;
}

/** sfxdelay and sfxdnum: one pending line, replaced by the next delayed one, that plays after its game ticks. */
internal sealed class NativeDelayedSpeech
{
    private (NativeHeroSpeech Speech, ulong Due)? pending;

    internal void Schedule(NativeHeroLine line, ulong tick) => pending = (line.Speech, tick + (ulong)Math.Max(0, line.DelayTicks));

    internal NativeHeroSpeech? Take(ulong tick)
    {
        if (pending is not { } wait || tick < wait.Due) return null;
        pending = null;
        return wait.Speech;
    }

    internal void Clear() => pending = null;
}

/** The line for an automatic item move the host refuses, kept until its receipt. */
internal sealed class NativeMoveSpeech
{
    private readonly Dictionary<ulong, NativeHeroSpeech> pending = [];

    internal void Sent(ulong sequence, NativeHeroSpeech refused)
    {
        if (sequence == 0) return;
        if (pending.Count >= 64) pending.Clear();
        pending[sequence] = refused;
    }

    internal void Retry(ulong previous, ulong next)
    {
        if (pending.Remove(previous, out var line)) Sent(next, line);
    }

    internal NativeHeroSpeech? Complete(ulong sequence, bool accepted)
        => pending.Remove(sequence, out var line) && !accepted ? line : null;
}
