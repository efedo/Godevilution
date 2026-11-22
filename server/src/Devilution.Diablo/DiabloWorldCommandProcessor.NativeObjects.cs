using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    /** Native objects.cpp OperateObject: direct family handlers; add each later operation here and in the owner's capability check. */
    private bool TryOperateNativeObject(AuthoritativePlayerState player, AuthoritativeWorldObject value,
        IReadOnlyList<AuthoritativePlayerState> participants, bool applyEffects, ulong appliedTick, out DiabloWorldIntentResult result)
    {
        result = DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (!world.OwnsNativePopulationLevel(value.LevelId))
            return false;
        switch (value.NativeObjectId) {
        case AuthoritativeDiabloQuads.SkullSwitch when world.OwnsDiabloSeal(value):
            // objects.cpp OperateLever: sound, disable selection, increment the frame, then change the map.
            if (applyEffects) {
                world.PlayNativeEffect("OperateLever", value);
                value.Activated = true;
                value.AnimationFrame++;
                world.RefreshDiabloQuadGeometry();
            }
            result = DiabloWorldIntentResult.Accepted;
            return true;
        case AuthoritativeHellQuests.SteelTome when value.QuestId == AuthoritativeHellQuests.Warlord:
            result = OperateSteelTome(player, value, applyEffects);
            return true;
        case AuthoritativeCavesQuests.MushroomPatch when value.QuestId == AuthoritativeCavesQuests.Mushroom:
            result = OperateMushroomPatch(player, value, participants, applyEffects);
            return true;
        case AuthoritativeCathedralQuestFloor.SignChest:
            result = OperateInnSignChest(player, value, participants, applyEffects);
            return true;
        case 61: case 62: case 63: case 64: case 67: case 77: case 89: case 90: case 92:
            if (!world.CanOperateNativeThemeItem(value)) return true;
            if (!applyEffects) { result = DiabloWorldIntentResult.Accepted; return true; }
            var itemObject = world.TryOperateNativeThemeItem(value, player, participants,
                () => AllocateWorldItemEntityId(participants));
            if (itemObject is not null) {
                random.Restore(itemObject.FinalRandomState);
                // Native OperateBookStand/OperateBookcase play ItemScroll; the other item objects are silent.
                if (value.NativeObjectId is 61 or 62 or 63 or 64)
                    world.PlayNativeEffect("ItemScroll", value);
                result = value.NativeObjectId is 62 or 63
                    ? ProvokeCatacombsZhar(player) ?? DiabloWorldIntentResult.Accepted
                    : DiabloWorldIntentResult.Accepted;
            }
            return true;
        case 41: case 71: case 72: case 73:
            return TryOperateCatacombsQuestObject(player, value, participants, applyEffects, appliedTick, out result);
        case 66: case 76: case 81: case 82:
            result = applyEffects ? OperateFountains(player, value, participants) : DiabloWorldIntentResult.Accepted;
            return true;
        case 79: case 80:
            result = applyEffects ? OperateRandomShrine(player, value, participants) : DiabloWorldIntentResult.Accepted;
            return true;
        case 59: case 60:
            result = applyEffects ? OperateShrine(player, value, participants) : DiabloWorldIntentResult.Accepted;
            return true;
        case 1: case 2:
            result = !applyEffects || world.TryOperateCathedralDoor(value.EntityId, participants)
                ? DiabloWorldIntentResult.Accepted : DiabloWorldIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            return true;
        case 42: case 43: case 74: case 75:
            result = !applyEffects || world.TryOperateNativeCatacombsDoor(value.EntityId, participants)
                ? DiabloWorldIntentResult.Accepted : DiabloWorldIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            return true;
        case 48:
            if (!world.CanOperateNativeSarcophagus(value)) return false;
            if (!applyEffects) { result = DiabloWorldIntentResult.Accepted; return true; }
            var sarcophagus = world.TryOperateNativeCathedralSarcophagus(value, player, participants,
                () => AllocateWorldItemEntityId(participants));
            if (sarcophagus is not null) {
                world.PlayNativeEffect("Sarcophagus", value);
                random.Restore(sarcophagus.FinalRandomState);
                result = DiabloWorldIntentResult.Accepted;
            }
            return true;
        case 5: case 6: case 7: case 68: case 69: case 70:
            if (!world.CanOperateNativeChest(value)) return false;
            if (!applyEffects) { result = DiabloWorldIntentResult.Accepted; return true; }
            result = OperateChest(player, value, participants);
            return true;
        default:
            return false;
        }
    }

    /** Native objects.cpp OperateChest: reseed, ordered loot, then the intrinsic AddMissile (wall traps remain ProcessObjects work). */
    private DiabloWorldIntentResult OperateChest(AuthoritativePlayerState player, AuthoritativeWorldObject chest,
        IReadOnlyList<AuthoritativePlayerState> participants)
    {
        var mutation = world.TryOperateNativeCathedralChest(chest, player, participants,
            () => AllocateWorldItemEntityId(participants), out var trapPlan);
        if (mutation is null)
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        world.PlayNativeEffect("ChestOpen", chest);
        random.Restore(mutation.FinalRandomState);
        if (trapPlan is not null) {
            var owner = world.NativePopulationForLevel(chest.LevelId)!;
            if (!owner.TryGetNativeChestFacts(chest, out var facts))
                throw new InvalidDataException("An opened native chest lost its generated slot.");
            var missile = DiabloCombatCommandProcessor.AddObjectTrapMissile(
                AllocateAuthoredProjectileEntityId(), chest.EntityId, chest.EntityId,
                chest.LevelId, facts!.ObjectSlot, trapPlan.SourceX, trapPlan.SourceY,
                trapPlan.TargetX, trapPlan.TargetY, trapPlan.Direction,
                trapPlan.Kind switch { AuthoritativeCatacombsChestTrapKind.Arrow => 0, AuthoritativeCatacombsChestTrapKind.FireArrow => 27, _ => 42 },
                intrinsicChest: true, random, owner.Depth);
            world.AddGameplayProjectile(missile.EntityId, missile);
            world.PlayNativeEffect("TriggerTrap", chest);
        }
        return DiabloWorldIntentResult.Accepted;
    }
}
