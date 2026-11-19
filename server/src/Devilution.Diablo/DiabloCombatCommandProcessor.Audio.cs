namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private void PlayAcidCastSound(AuthoritativeCombatTarget monster)
        => world.PlayNativeEffect(random.GenerateRnd(2) == 0 ? "SpellAcid" : "SpellAcid1",
            monster.LevelId, monster.PositionX, monster.PositionY, monster.EntityId);

    // Command logs without a replay revision predate the remaining native sound draws.
    internal bool ReplayLegacySoundRandom { get; set; }

    private bool UsesNativePlayerSoundRandom => useNativePlayerActionTiming && !ReplayLegacySoundRandom;

    private void PlayHeroSound(AuthoritativePlayerState player, string speech)
    {
        if (useNativePlayerActionTiming && world.NativeAudio is not null)
            world.PlayNativeEffect(DiabloNativeAudioCatalog.Hero(player.CharacterClassId, speech), player);
    }

    private void PlayNativePlayerHitSound(AuthoritativePlayerState player)
    {
        // players.cpp Player::Say -> RndSFX(ArghClang). All six native classes map it to a two-way variant.
        var choice = random.GenerateRnd(2);
        if (world.NativeAudio is not null)
            world.PlayNativeEffect(DiabloNativeAudioCatalog.Variant(
                DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "ArghClang"), choice), player);
    }

    // monsters.cpp Monster::playEffect draws before testing audio availability.
    private void PlayNativeMonsterEffect(AuthoritativeCombatTarget monster, string action)
    {
        if (!ReplayLegacySoundRandom)
            world.PlayNativeMonsterSound(monster, action, random.GenerateRnd(2));
    }

    private void GrantAudibleExperience(AuthoritativePlayerState player, uint amount)
    {
        var previousLevel = player.CharacterLevel;
        DiabloPlayerProgression.GrantExperience(player, amount, experience);
        if (useNativePlayerActionTiming)
            world.PlayNativeLevelUp(player, previousLevel);
    }
}
