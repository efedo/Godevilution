using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Per-sprite rules from world_renderer.cpp; colour translations are supplied by the native art. */
public readonly record struct NativeActorLighting(bool FullBright = false, int Bias = 0, bool Infravision = false, bool HideInDarkness = false)
{
    public NativeActorShade Resolve(float light) => new(FullBright || Infravision && light > 8, Bias, !HideInDarkness || light < 15);

    public NativeActorShade Resolve(byte light) => new(FullBright || Infravision && light > 8, Bias, !HideInDarkness || light < 15);

    /** DrawPlayerSprite: MyPlayer is unshaded in vanilla; other players use max(light-5,0). */
    public static NativeActorLighting Player(bool local, bool infravision = false) => local ? new(true) : new(false, -5, infravision);

    /** DrawMonster: unique/stone/infra translations bypass the light table. */
    public static NativeActorLighting Monster(MonsterSnapshot value, bool infravision = false)
        => new(value.IsUnique || value.HasNativeUniqueType || value.Petrified, Infravision: infravision);

    /** DrawDungeon: unique corpse translations bypass shading; all corpses are omitted at level 15. */
    public static NativeActorLighting Corpse(CorpseSnapshot value) => new(value.HasNativeUniqueType, HideInDarkness: true);

    /** DrawItem draws the cursor outline before the item in full palette color. */
    public static NativeActorLighting ItemOutline => new(true);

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

public readonly record struct NativeActorShade(bool FullBright, int Bias, bool Visible)
{
    public byte Level(byte cellLight) => FullBright ? (byte)0 : (byte)Math.Clamp(cellLight + Bias, 0, 15);
}
