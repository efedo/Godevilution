using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Replay;
using Devilution.Server.Stores;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class SeededCombatReplayTests
{
    [Theory]
    [InlineData(1, false, 93, 2099874674U)]
    [InlineData(2, false, 100, 2901319629U)]
    [InlineData(1, true, 7, 2099874674U)]
    [InlineData(2, true, 0, 2901319629U)]
    public void TheReplayVersionSelectsRecordedOrNativeAdmission(
        int version, bool ranged, int hitPointsOrArrowDamage, uint expectedRandomState)
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "replay", "gameplay-class-physical-damage-warrior.json");
        var json = JsonNode.Parse(File.ReadAllText(fixturePath))!.AsObject();
        json.Remove("content_manifest");
        json["format_version"] = version;
        json["rng_seed"] = 2588;
        json["initial_state"]!["combat_target_armor_class"] = 41;
        if (ranged)
            json["initial_state"]!["equipment"]![0]!["item_type"] = 3;
        var fixture = ReplayFixtureLoader.Load(json.ToJsonString());
        var initial = fixture.InitialState;
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "server/content/base/classes.tsv")))
            root = root.Parent;
        Assert.NotNull(root);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv("classes.tsv",
            File.ReadAllText(Path.Combine(root.FullName, "server/content/base/classes.tsv")));
        var warrior = classes.GetRequired(0);
        var executor = new StoreSimulationExecutor(new(), 0, startingLife: initial.Life, startingLifeMaximum: initial.Life,
            startingPlayerClasses: classes, startingPlayerClass: warrior, startingAttributes: warrior.CreateStartingAttributes(),
            startingEquipment: initial.Equipment.Select(item => item.ToEquippedStoreItem()).ToArray(),
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [new(9, 1, 0, 100, armorClass: initial.CombatTargetArmorClass)],
            startingRandomSeed: (uint)fixture.RngSeed);

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new(executor));
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        // The recorded hash rolls 48 against 49%. The native first draw is 65
        // and misses, leaving the stream immediately after that draw.
        Assert.Equal(expectedRandomState, result.FinalSnapshot.RandomState);
        if (ranged)
            Assert.Equal(hitPointsOrArrowDamage, Assert.Single(result.FinalSnapshot.Projectiles).Damage);
        else
            Assert.Equal(hitPointsOrArrowDamage, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
    }
}
