using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Per-sprite rules from world_renderer.cpp; colour translations are supplied by the native art. */
public readonly record struct NativeActorLighting(bool FullBright = false, int Bias = 0, bool Infravision = false,
    bool HideInDarkness = false, bool UnlitTile = false)
{
    public NativeActorShade Resolve(float light)
    {
        var infrared = Infravision && (UnlitTile || light > 8);
        return new(FullBright || infrared, Bias, !HideInDarkness || light < 15, infrared);
    }

    public NativeActorShade Resolve(byte light) => Resolve((float)light);

    /** DrawPlayerSprite: MyPlayer is unshaded in vanilla; other players use max(light-5,0). */
    public static NativeActorLighting Player(bool local, bool infravision = false, bool unlit = false)
        => local ? new(true) : new(false, -5, infravision, UnlitTile: unlit);

    /** DrawMonster: unique/stone/infra translations bypass the light table. */
    public static NativeActorLighting Monster(MonsterSnapshot value, bool infravision = false, bool unlit = false)
        => new(value.IsUnique || value.HasNativeUniqueType || value.Petrified, Infravision: infravision, UnlitTile: unlit);

    /** DrawDungeon: unique corpse translations bypass shading; all corpses are omitted at level 15. */
    public static NativeActorLighting Corpse(CorpseSnapshot value)
        => value.NativeShatter is not null ? new(FullBright: true)
            : new(value.HasNativeUniqueType && !value.NativeStoneShatter, HideInDarkness: true);

    /** DrawObject / objdat.tsv ObjectDataFlags::Light; these are the only vanilla unshaded rows. */
    public static NativeActorLighting Object(uint type) => new(type is 0 or 3 or 8 or 10 or >= 15 and <= 19 or 26 or >= 44 and <= 47 or 91, HideInDarkness: true);

    /** DrawMissilePrivate: AddMissile value-initializes _miLightFlag=false; AddAcidPuddle and monster charges set it. */
    public static NativeActorLighting Missile(ProjectileSnapshot value, bool uniqueSource = false)
        => new(uniqueSource || !((AuthoritativeProjectileBehavior)value.Behavior == AuthoritativeProjectileBehavior.AcidPuddle
            || value.NativeVisual == NativeProjectileVisual.AcidPuddle || value.NativeMissileId is "AcidPuddle" or "Rhino"));

    public static bool ViewerInfravision(PlayerSnapshot viewer)
    {
        for (var i = 0; i < viewer.StatusEffects.Count; i++)
            if (viewer.StatusEffects[i] is { Behavior: StatusEffectBehavior.Infravision, RemainingTicks: > 0 }) return true;
        return false;
    }

    public static bool UniqueMissileSource(Snapshot snapshot, uint id)
    {
        for (var i = 0; i < snapshot.Monsters.Count; i++)
            if (snapshot.Monsters[i].EntityId == id) return snapshot.Monsters[i].IsUnique || snapshot.Monsters[i].HasNativeUniqueType;
        for (var i = 0; i < snapshot.Corpses.Count; i++)
            if (snapshot.Corpses[i].EntityId == id) return snapshot.Corpses[i].HasNativeUniqueType;
        return false;
    }
}

public readonly record struct NativeActorShade(bool FullBright, int Bias, bool Visible, bool Infrared = false)
{
    public byte Level(byte cellLight) => FullBright ? (byte)0 : (byte)Math.Clamp(cellLight + Bias, 0, 15);
}
