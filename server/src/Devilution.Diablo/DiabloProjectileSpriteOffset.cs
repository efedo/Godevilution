namespace Devilution.Diablo;

/** Native position.offset retained independently of traveled coordinates during an impact. Cosmetic only. */
public readonly record struct DiabloProjectileSpriteOffset(int X, int Y)
{
    internal void Validate(AuthoritativeProjectilePhase phase, AuthoritativeNativeMonsterMissileState? source)
    {
        if (X is < sbyte.MinValue or > sbyte.MaxValue || Y is < sbyte.MinValue or > sbyte.MaxValue
            || phase != AuthoritativeProjectilePhase.Impact
            || source?.Kind is not (AuthoritativeNativeMonsterMissileKind.ChargedBolt or AuthoritativeNativeMonsterMissileKind.Fireball)
            || source.Kind == AuthoritativeNativeMonsterMissileKind.ChargedBolt && (X != 0 || Y != 0))
            throw new InvalidDataException("Invalid retained native missile sprite offset.");
    }
}
