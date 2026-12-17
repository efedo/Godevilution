using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** control_panel.cpp CheckPanelInfo: Shift+click on the readied-spell button sets _pRSpell to SpellID::Invalid. */
public sealed class NativeReadiedSpellTests
{
    private static readonly AuthoritativeSpellSource Firebolt = new("firebolt", "Firebolt", 1, 1, CastSourceKind.MemorizedSpell, null);
    private static readonly AuthoritativeSpellSource Healing = new("healing", "Healing", 2, 1, CastSourceKind.MemorizedSpell, null);

    [Fact]
    public async Task ClearedSpellStaysClearedUntilAnotherIsReadied()
    {
        await using var scene = new Main();
        AuthoritativeSpellSource[] sources = [Firebolt, Healing];

        // Without the clear, an unset key falls back to the first source.
        Assert.Same(Firebolt, scene.ReadiedSpell(sources));
        scene.ReadySpell(Healing);
        Assert.Same(Healing, scene.ReadiedSpell(sources));

        scene.ClearReadiedSpellFromPanel();
        Assert.Null(scene.ReadiedSpell(sources));

        scene.ReadySpell(Firebolt);
        Assert.Same(Firebolt, scene.ReadiedSpell(sources));
    }
}
