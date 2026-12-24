using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/**
 * A memorized spell at effective level 0 has no cast source, yet native keeps it readied (_pRSpell) and draws its
 * icon greyed. Only human Classic play keeps it; scripted runs and Debug drop it as the source selector always has.
 */
public static class ZeroLevelReadiedSpell
{
    /** The spellbook source to keep showing as readied, or null when the readied spell should be dropped. */
    public static AuthoritativeSpellSource? Retain(PlayerSnapshot? player, IReadOnlyList<AuthoritativeSpellSource> castSources,
        uint spellId, CastSourceKind kind, bool humanClassic)
    {
        if (!humanClassic || player is null || kind != CastSourceKind.MemorizedSpell || spellId == 0) return null;
        foreach (var source in castSources)
            if (source.SpellId == spellId && source.Kind == CastSourceKind.MemorizedSpell) return null;
        return AuthoritativeSpellSourceSelector.GetSpellbookSource(player, [], spellId) is { Kind: CastSourceKind.MemorizedSpell } known
            ? known : null;
    }
}
