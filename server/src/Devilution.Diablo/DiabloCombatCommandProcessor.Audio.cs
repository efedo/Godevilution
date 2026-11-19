namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private void PlayAcidCastSound(AuthoritativeCombatTarget monster)
        => world.PlayNativeEffect(random.GenerateRnd(2) == 0 ? "SpellAcid" : "SpellAcid1",
            monster.LevelId, monster.PositionX, monster.PositionY, monster.EntityId);

    private void PlayHeroSound(AuthoritativePlayerState player, string speech, int variants = 1, bool local = false)
    {
        if (world.NativeAudio is null || !useNativePlayerActionTiming)
            return;
        var sound = DiabloNativeAudioCatalog.Hero(player.CharacterClassId, speech);
        if (variants > 1)
            sound = DiabloNativeAudioCatalog.PreviewVariant(sound, random.State, variants);
        world.PlayNativeEffect(sound, player, local);
    }

    private void PlayNativePlayerHitSound(AuthoritativePlayerState player)
    {
        var choice = random.GenerateRnd(2);
        if (world.NativeAudio is not null)
            world.PlayNativeEffect(DiabloNativeAudioCatalog.Variant(
                DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "ArghClang"), choice), player);
    }

    private void PreviewMonsterSound(AuthoritativeCombatTarget monster, string action)
    {
        if (world.NativeAudio is not null)
            world.PlayNativeMonsterSound(monster, action, DiabloNativeAudioCatalog.PreviewChoice(random.State, 2));
    }

    private void PlayNativeRallySound(AuthoritativeCombatTarget monster)
    {
        // Native MonsterSpecialStand checks the current frame before advancing animation.
        if (world.NativeAudio is not null && !monster.IsPetrified && monster.HitPointsQ6 > 0
            && monster.NativePresentationCursor is { Action: NativeMonsterPresentationAction.Rally } cursor
            && monster.NativeInitialization is { SpecialAttackEffectFrame: > 0 } initialization
            && cursor.ElapsedTicks / (ulong)cursor.TicksPerFrame == (ulong)(initialization.SpecialAttackEffectFrame - 1))
            PreviewMonsterSound(monster, "special");
    }

    private void GrantAudibleExperience(AuthoritativePlayerState player, uint amount)
    {
        var previousLevel = player.CharacterLevel;
        DiabloPlayerProgression.GrantExperience(player, amount, experience);
        if (useNativePlayerActionTiming)
            world.PlayNativeLevelUp(player, previousLevel);
    }
}
