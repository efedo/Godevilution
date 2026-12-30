using System.Text.Json;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private sealed record QuestSetLevelEvidence(uint Level, int ReturnX, int ReturnY, string Geometry, int SpellLevel,
        uint PaletteVariant, uint[] UsedObjects, ulong Tick);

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
        var pictures = 0;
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
            await Snap("entry");
            if (number == 1) {
                await OpenLeoricGateAsync();
                await Snap("gate-open");
                await DefeatNativeCampaignUnique(main, level, 1);
                Require(main.ObservedSnapshot!.WorldItems.Any(item => item.LevelId == level
                    && item.State.ItemIndex == 7 && item.State.UniqueId == 1), "Leoric did not drop the Undead Crown.");
                await Snap("king-dead");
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
                    if (attempt % 6 == 0) await Snap("cave");
                }
                Require(Geometry(level).NativeSetLevel?.PaletteVariant == 2, "Poisoned Water did not switch to its purified palette.");
                await Snap("purified");
            } else {
                foreach (var y in new[] { 30, 46 }) {
                    var prior = GeometryDigest(main.ObservedSnapshot!, level);
                    await CatacombsQuestOperateAsync(main, main.ObservedSnapshot!.Objects.Single(value =>
                        value.LevelId == level && value.PositionX == 37 && value.PositionY == y));
                    Require(GeometryDigest(main.ObservedSnapshot!, level) != prior, $"Chamber lever at (37,{y}) did not change its linked region.");
                    await Snap("lever");
                }
                await CatacombsQuestOperateAsync(main, CurrentObject(25));
                Require(GuardianLevel() == 1 && main.ObservedSnapshot!.Projectiles.Any(value => value.LevelId == level && value.SpellId == 7),
                    "The Chamber book did not teach Guardian and cast it.");
                await Snap("book");
            }
            Require(Quest().Completed && Player().Life > 0, $"The {target} set-level objective did not complete.");
            WriteEvidence(directory, "quest-set-level.json", new QuestSetLevelEvidence(level,
                trigger.TriggerX + offsetX, trigger.TriggerY + offsetY, GeometryDigest(main.ObservedSnapshot!, level),
                GuardianLevel(), Geometry(level).NativeSetLevel!.PaletteVariant, Used(), main.ObservedSnapshot!.Tick));
        } else {
            var checkpoint = JsonSerializer.Deserialize<QuestSetLevelEvidence>(System.IO.File.ReadAllText(evidencePath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            // The host holds its clock until the client joins, so the first snapshot is the restored save. Monsters act
            // again before this check runs, and a charging Horned Demon can push the hero.
            var restored = main.ObservedInitialConnection?.FirstWireSnapshot
                ?? throw new InvalidOperationException("The resumed session has no first snapshot.");
            var resumedHero = restored.Players.Single();
            GD.Print($"Set-level resume: evidence tick {checkpoint!.Tick}, first snapshot tick {restored.Tick} at ({resumedHero.PositionX},{resumedHero.PositionY}), "
                + $"checked at tick {main.ObservedSnapshot!.Tick} at ({Player().PositionX},{Player().PositionY}).");
            Require(checkpoint is not null && checkpoint.Level == level, $"The {target} evidence belongs to another level.");
            // Name every difference: the session files are gone by the time a failure is read.
            var changes = new List<string>();
            void Same<T>(string name, T saved, T now)
            {
                if (!EqualityComparer<T>.Default.Equals(saved, now)) changes.Add($"{name} {saved} -> {now}");
            }
            Same("level", level, resumedHero.LevelId);
            Same("hero", previous.EntityId, resumedHero.EntityId);
            Same("position", ((int)previous.X, (int)previous.Y), ((int)resumedHero.PositionX, (int)resumedHero.PositionY));
            Same("content", previous.ContentHash, identity.ContentManifestHash);
            Same("ruleset", previous.RulesetHash, identity.RulesetIdentityHash);
            Same("quest completed", true, Quest().Completed);
            Same("render depth", artDepth, Geometry(level).NativeSetLevel?.RenderDepth);
            Same("geometry", checkpoint!.Geometry, GeometryDigest(main.ObservedSnapshot!, level));
            Same("palette", checkpoint.PaletteVariant, Geometry(level).NativeSetLevel?.PaletteVariant);
            Same("Guardian level", checkpoint.SpellLevel, GuardianLevel());
            var used = Used();
            foreach (var id in checkpoint.UsedObjects.Except(used).Concat(used.Except(checkpoint.UsedObjects))) {
                var changed = main.ObservedSnapshot!.Objects.SingleOrDefault(value => value.EntityId == id);
                changes.Add($"object {id} (type {changed?.NativeObjectId} at {changed?.PositionX},{changed?.PositionY}) used -> {used.Contains(id)}");
            }
            Require(changes.Count == 0, $"Cold resume inside {target} at tick {main.ObservedSnapshot!.Tick} changed: {string.Join("; ", changes)}.");
            Require(Geometry(level).WarpTriggers.Any(warp => warp.WarpId == enter + 1 && warp.Available
                && warp.TargetLevelId == parent), "The native set-level return route is unavailable.");
            await Snap("resumed");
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

        // Windowed runs keep pictures of the level; the launcher copies them to .local/captures.
        async Task Snap(string name)
        {
            if (!NativeWarriorVisible) return;
            var file = $"set-level-{target!.ToLowerInvariant()}-{(previous is null ? 1 : 2)}{++pictures:00}-{name}.png";
            await Capture(System.IO.Path.Combine(directory, file));
            GD.Print($"Set-level picture {file} at ({Player().PositionX},{Player().PositionY}).");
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
