namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private void PlayAcidCastSound(AuthoritativeCombatTarget monster)
        => world.PlayNativeEffect(random.GenerateRnd(2) == 0 ? "SpellAcid" : "SpellAcid1",
            monster.LevelId, monster.PositionX, monster.PositionY, monster.EntityId);

    // Replays select the recorded combat behaviour. Saves continue with the live rules.
    private uint? soundRandomReplayVersion;
    internal uint? SoundRandomReplayVersion {
        get => soundRandomReplayVersion;
        set {
            soundRandomReplayVersion = value;
            var recorded = rules.GameVariant == DiabloGameVariant.Hellfire
                || value is < DiabloSimulation.NativeSeededRollReplayVersion;
            items = items?.WithRecordedSeededRolls(recorded);
            monsterSpawnPlanner = monsterSpawnPlanner?.WithRecordedSeededRolls(recorded);
        }
    }
    private bool UsesNativeSeededRolls => rules.GameVariant == DiabloGameVariant.Diablo
        && SoundRandomReplayVersion is not < DiabloSimulation.NativeSeededRollReplayVersion;
    private bool UsesCurrentNativeActionRules => SoundRandomReplayVersion is not < 6;
    private bool ReplayLegacySoundRandom => SoundRandomReplayVersion == 0;
    private bool UsesCurrentNativeSoundRules => SoundRandomReplayVersion is not < 2;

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
