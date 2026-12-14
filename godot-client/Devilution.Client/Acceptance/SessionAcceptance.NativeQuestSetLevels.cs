using System.Text.Json;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private sealed record QuestSetLevelEvidence(uint Level, int ReturnX, int ReturnY, string Geometry, int SpellLevel,
        uint PaletteVariant, uint[] UsedObjects);

    private async Task VerifyNativeQuestSetLevelAsync(Main main, string directory, string phase, Evidence? previous)
    {
        var target = System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_QUEST_SET_LEVEL");
        var (number, questId, parent, artDepth, entryX, entryY, offsetX, offsetY) = target switch {
            "Leoric" => (1U, 3013U, 3U, 1U, 83, 44, 1, 0),
            "Chamber" => (2U, 3015U, 6U, 5U, 70, 40, 1, 0),
            "Water" => (4U, 3014U, 2U, 9U, 31, 83, 0, 1),
            _ => throw new InvalidOperationException($"Unknown quest set level '{target}'."),
        };
        var level = 0x8000_0001 + number * 2;
        var enter = 0x4000_0100 + number * 2;
        var identity = main.ObservedIdentity!;
        var evidencePath = System.IO.Path.Combine(directory, "quest-set-level.json");
        if (previous is null) {
            Require(Player().LevelId == 0 && !Quest().Unavailable, "Start the set-level quest journey in Town with the quest selected.");
            for (uint depth = 1; depth <= parent; depth++) {
                if (depth == 5) await CompleteBannerForCatacombsDescentAsync(main);
                await TravelNativeWarriorAsync(main, directory, depth);
            }
            if (number == 2)
                await CatacombsQuestOperateAsync(main, CurrentObject(41), questId, 235);

            var trigger = Geometry(parent).WarpTriggers.Single(warp => warp.WarpId == enter);
            Require(trigger.Available && trigger.TargetLevelId == level, "The native set-level entrance is unavailable.");
            await TravelNativeWarriorAsync(main, directory, level);
            Require(Player().PositionX == entryX && Player().PositionY == entryY && Geometry(level).NativeSetLevel?.RenderDepth == artDepth,
                "The set-level entry did not use the native spawn and render family.");
            if (number == 1) {
                await OpenLeoricGateAsync();
                await DefeatNativeCampaignUnique(main, level, 1);
                Require(main.ObservedSnapshot!.WorldItems.Any(item => item.LevelId == level
                    && item.State.ItemIndex == 7 && item.State.UniqueId == 1), "Leoric did not drop the Undead Crown.");
            } else if (number == 4) {
                var pursuit = new NativeMeleePursuit(identity.TickRateHz);
                var regroups = new NativeRegroupBudget(main.ObservedSnapshot!, level);
                for (var attempt = 0; attempt < 160 && !Quest().Completed; attempt++) {
                    if (!main.ObservedSnapshot!.Monsters.Any(value => value.LevelId == level && value.Alive && !value.IsPlayerMinion)) {
                        await Until(() => Quest().Completed, "The Poisoned Water cave did not purify after its last enemy died.");
                        break;
                    }
                    MonsterSnapshot monster;
                    try {
                        monster = await FindNativeMeleeTargetAsync(main, level, 80, preferredTarget: null, pursuit);
                    } catch (NativeMeleeChaseBudgetException chase) when (regroups.Allow(main.ObservedSnapshot!)) {
                        // Fleeing Fallen spend every per-target chase; let the pack regroup, then chase afresh.
                        GD.Print($"Poisoned Water: {chase.Message} Regroup {regroups.Idle}/{NativeRegroupBudget.MaximumIdleRegroups} since the last kill; holding at ({Player().PositionX},{Player().PositionY}) for the pack.");
                        var hold = main.ObservedSnapshot!.Tick;
                        await WaitForNativeDeepCombatAsync(main, "Poisoned Water regroup hold",
                            reached: snapshot => NativeMeleePursuit.RegroupHoldEnded(snapshot, hold),
                            seconds: NativeMeleePursuit.RegroupHoldSeconds + 10);
                        pursuit = new NativeMeleePursuit(identity.TickRateHz);
                        continue;
                    }
                    await AttackNativeWarriorTargetAsync(main, level, monster.EntityId, NativeWarriorAttacksPerFloor);
                }
                Require(Geometry(level).NativeSetLevel?.PaletteVariant == 2, "Poisoned Water did not switch to its purified palette.");
            } else {
                foreach (var y in new[] { 30, 46 }) {
                    var prior = GeometryDigest(main.ObservedSnapshot!, level);
                    await CatacombsQuestOperateAsync(main, main.ObservedSnapshot!.Objects.Single(value =>
                        value.LevelId == level && value.PositionX == 37 && value.PositionY == y));
                    Require(GeometryDigest(main.ObservedSnapshot!, level) != prior, $"Chamber lever at (37,{y}) did not change its linked region.");
                }
                await CatacombsQuestOperateAsync(main, CurrentObject(25));
                Require(GuardianLevel() == 1 && main.ObservedSnapshot!.Projectiles.Any(value => value.LevelId == level && value.SpellId == 7),
                    "The Chamber book did not teach Guardian and cast it.");
            }
            Require(Quest().Completed && Player().Life > 0, $"The {target} set-level objective did not complete.");
            WriteEvidence(directory, "quest-set-level.json", new QuestSetLevelEvidence(level,
                trigger.TriggerX + offsetX, trigger.TriggerY + offsetY, GeometryDigest(main.ObservedSnapshot!, level),
                GuardianLevel(), Geometry(level).NativeSetLevel!.PaletteVariant, Used()));
        } else {
            var checkpoint = JsonSerializer.Deserialize<QuestSetLevelEvidence>(System.IO.File.ReadAllText(evidencePath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var resumedHero = Player();
            Require(checkpoint is not null && checkpoint.Level == level && resumedHero.LevelId == level
                && resumedHero.EntityId == previous.EntityId && resumedHero.PositionX == previous.X && resumedHero.PositionY == previous.Y
                && previous.ContentHash == identity.ContentManifestHash && previous.RulesetHash == identity.RulesetIdentityHash
                && Quest().Completed && Geometry(level).NativeSetLevel?.RenderDepth == artDepth
                && checkpoint.Geometry == GeometryDigest(main.ObservedSnapshot!, level)
                && checkpoint.PaletteVariant == Geometry(level).NativeSetLevel?.PaletteVariant
                && checkpoint.SpellLevel == GuardianLevel() && checkpoint.UsedObjects.SequenceEqual(Used()),
                $"Cold resume inside {target} changed its quest, geometry, objects, palette or Guardian level.");
            Require(Geometry(level).WarpTriggers.Any(warp => warp.WarpId == enter + 1 && warp.Available
                && warp.TargetLevelId == parent), "The native set-level return route is unavailable.");
            await TravelNativeWarriorAsync(main, directory, parent);
            Require(Player().PositionX == checkpoint!.ReturnX && Player().PositionY == checkpoint.ReturnY,
                $"The {target} exit did not return to its exact parent tile.");
            if (number == 4) {
                await TravelNativeWarriorAsync(main, directory, 1);
                await TravelNativeWarriorAsync(main, directory, 0);
                var healer = main.ObservedSnapshot!.NativeTownResidents.Single(value => value.TownerId == 1);
                await MoveAdjacentToNativePosition(main, _ => new ObjectSnapshot {
                    LevelId = 0, PositionX = healer.PositionX, PositionY = healer.PositionY,
                });
                var sequence = main.ObservedLastQueuedSequence;
                await Click(() => CaptureResidentPoint(main, healer.PositionX, healer.PositionY));
                await AcceptedAndSettled(main, sequence, "Talk to Pepin after cleansing the water");
                await VerifyCatacombsQuestTextAsync(main, questId, 41);
                await CatacombsQuestPickupAsync(main, main.ObservedSnapshot!.WorldItems.Single(value => value.State.ItemIndex == 11));
                await TravelNativeWarriorAsync(main, directory, 1);
                await TravelNativeWarriorAsync(main, directory, 0);
                Require(Quest().Completed && Quest().Variable1 == 2
                    && !main.ObservedSnapshot!.WorldItems.Any(value => value.State.ItemIndex == 11),
                    "Another Town visit did not retain Pepin's single reward.");
            }
        }

        var hero = Player();
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, SetLevel = target, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, hero.EntityId, ClassId = hero.CharacterClassId,
            hero.LevelId, X = hero.PositionX, Y = hero.PositionY, Sequence = main.ObservedLastQueuedSequence,
        });

        // sklkng2.dun seals the entrance hall. setmaps.cpp AddSKingObjs links the gate towards Leoric to the lever at
        // (64,59), behind the hall's south door. A monster can open that door first, even
        // under the click, which then closes it: check the result and operate it once more.
        async Task OpenLeoricGateAsync()
        {
            foreach (var (x, y, name) in new[] { (65, 54, "south door"), (64, 59, "gate lever") }) {
                ObjectSnapshot Current() => main.ObservedSnapshot!.Objects.Single(value => value.LevelId == level
                    && value.PositionX == x && value.PositionY == y);
                var part = Current();
                for (var attempt = 0; attempt < 2 && !Current().Activated; attempt++) {
                    await MoveAdjacentToNativePosition(main, _ => Current(), NativeObjectObstruction(main, part));
                    if (Current().Activated) break;
                    var prior = GeometryDigest(main.ObservedSnapshot!, level);
                    var sequence = main.ObservedLastQueuedSequence;
                    await ClickWorld(main, x, y);
                    await AcceptedObjectOperationAndSettled(main, sequence, part.EntityId, $"Operate the tomb's {name}");
                    Require(!Current().Activated || GeometryDigest(main.ObservedSnapshot!, level) != prior,
                        $"The tomb's {name} at ({x},{y}) did not change its linked region.");
                }
                Require(Current().Activated, $"The tomb's {name} at ({x},{y}) did not stay open after two operations.");
                GD.Print($"Native quest Leoric: {name} at ({x},{y}) open at tick {main.ObservedSnapshot!.Tick}.");
            }
        }

        PlayerSnapshot Player() => main.ObservedSnapshot!.Players.Single();
        QuestSnapshot Quest() => main.ObservedSnapshot!.Quests.Single(value => value.QuestId == questId);
        LevelGeometrySnapshot Geometry(uint id) => main.ObservedSnapshot!.LevelGeometry.Single(value => value.LevelId == id);
        ObjectSnapshot CurrentObject(uint type) => main.ObservedSnapshot!.Objects.Single(value =>
            value.LevelId == Player().LevelId && value.NativeObjectId == type);
        int GuardianLevel() => (int)(Player().MemorizedSpells.FirstOrDefault(value => value.SpellId == 7)?.Level ?? 0);
        uint[] Used() => main.ObservedSnapshot!.Objects.Where(value => value.LevelId == level && (value.Activated || value.Destroyed))
            .Select(value => value.EntityId).Order().ToArray();
    }
}
