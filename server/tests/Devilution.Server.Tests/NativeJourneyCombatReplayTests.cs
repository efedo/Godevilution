using System.Reflection;
using System.Text.Json;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Protocol.CommandLog;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Xunit;

namespace Devilution.Server.Tests;

/** Private captured sessions are replayed through the real executor without either game process. */
public sealed class NativeJourneyCombatReplayTests(ITestOutputHelper output)
{
    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public void RecordedL13SnowWitchPursuitReportsItsDamageAndReceipts()
        => RecordedCombatRetainsReceiptsAndReportsEveryDamageTick("HELL28", 15, 53588, 55868);

    [Theory(Explicit = true)]
    [Trait("Category", "Slow")]
    [InlineData("CAVES", 3UL, 7600UL, 8224UL)]
    [InlineData("HELL", 4UL, 10800UL, 11820UL)]
    public void RecordedCombatRetainsReceiptsAndReportsEveryDamageTick(string name, ulong generation, ulong firstTick, ulong lastTick)
    {
        var directory = Environment.GetEnvironmentVariable("GODEVILUTION_COMBAT_REPLAY_" + name);
        var profile = Environment.GetEnvironmentVariable("GODEVILUTION_JOURNEY_REGRESSION_PROFILE");
        var destination = Environment.GetEnvironmentVariable("GODEVILUTION_COMBAT_REPLAY_OUTPUT");
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(profile) || string.IsNullOrWhiteSpace(destination))
            Assert.Skip("Select a private combat command log, compiled native profile and local diagnostic output directory.");
        var records = CommandLogReader.ReadAll(Path.Combine(directory!, HostCommandLog.LogFileName));
        Assert.DoesNotContain(records, row => row.RecordsDropped is not null);
        var marker = records.Select((record, index) => (record, index)).Single(row => row.record.Checkpoint?.Generation == generation);
        var document = AuthoritativeCohortStore.DeserializeDocument(File.ReadAllBytes(Path.Combine(directory!, marker.record.Checkpoint.FileName)));
        var saved = new DiabloCohortCodec().Deserialize(document.SerializedModuleState);
        var packs = new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry",
            "native_catacombs_population", "native_caves_population", "native_hell_population" }
            .Where(dir => Directory.Exists(Path.Combine(profile!, dir)))
            .Select(dir => ContentPackLoader.LoadManifestDirectory(Path.Combine(profile!, dir))).ToArray();
        var activation = DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap.ActivateNativeTownClass(
            ComposedContent.Compose(new(packs[0].Id, packs[0].Version, packs)), saved.Participants[0].Player.CharacterClassId,
            saved.Configuration.InitialRandomSeed, saved.Configuration.GameMode);
        var template = activation.PlayerLoadouts.CreateTemplate("default", saved.Participants[0].Player.CharacterClassId,
            null, null, null, 0, null, 75, 68);
        var executor = new StoreSimulationExecutor(activation, (_, _) => template, null,
            AuthoritativeProtocolFeatures.TargetCellPathing | AuthoritativeProtocolFeatures.QueuedRangedAttacks
                | AuthoritativeProtocolFeatures.CommitBoundaryCommandSnapshots);
        using var prepared = executor.PrepareCohortRestore(new AuthoritativeModuleCohortState(document.Identity.ModuleId,
            document.Identity.ModuleFormatVersion, document.Tick,
            document.Participants.Select(participant => new AuthoritativeModuleCohortParticipant(participant.SessionId, participant.EntityId)).ToArray(),
            document.SerializedModuleState));
        var commands = new AuthoritativeCommandServer(executor, CommandAdmissionPolicy.ForLiveHost(document.Identity.TickRateHz));
        commands.InitializeCohortState(new(document.Tick, document.NextServerReceiptSequence,
            document.Participants.Select(participant => new AuthoritativeSessionCommandLedger(participant.SessionId, participant.CommandReceipts) {
                RetiredThroughClientSequence = participant.RetiredThroughClientSequence,
            }).ToArray()));
        executor.CommitCohortRestore(prepared);
        var participant = Assert.Single(document.Participants);
        var simulation = (DiabloSimulation)typeof(StoreSimulationExecutor).GetProperty("simulation", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(executor)!;
        Directory.CreateDirectory(destination!);
        var path = Path.Combine(destination!, name.ToLowerInvariant() + "-replay.jsonl");
        using var writer = new StreamWriter(path);
        var loggedCommands = records.Skip(marker.index + 1).Where(record => record.ServerCommand is not null)
            .Select(record => record.ServerCommand).ToArray();
        var nextCommand = 0;
        var previousLife = executor.GetPlayerState(participant.SessionId).Life;
        var hits = 0;
        for (var tick = document.Tick + 1; tick <= lastTick; tick++) {
            commands.AdvanceTo(tick);
            while (nextCommand < loggedCommands.Length && loggedCommands[nextCommand].CurrentTick <= tick) {
                var logged = loggedCommands[nextCommand++];
                Assert.Equal(tick, logged.CurrentTick);
                var actual = commands.Process(logged.SessionId, logged.Command.Clone(), tick);
                Assert.True(logged.Result.Equals(actual), $"Replay {name} sequence {logged.Command.ClientSequence}: logged {logged.Result}; replayed {actual}.");
                if (tick >= firstTick) writer.WriteLine(JsonSerializer.Serialize(new { Tick = tick, Command = logged.Command.ToString(), Receipt = actual.ToString() }));
            }
            var player = executor.GetPlayerState(participant.SessionId);
            var events = executor.DrainEvents(participant.SessionId, participant.EntityId, tick);
            if (tick >= firstTick && (player.Life != previousLife || tick % 10 == 0)) {
                var nearby = simulation.WorldState.CombatTargets.Values.Where(monster => monster.LevelId == player.LevelId
                    && monster.HitPointsQ6 > 0 && Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY)) <= 8)
                    .Select(monster => new { monster.EntityId, Type = monster.NativeInitialization?.InitialState.Type, monster.NativeAi,
                        monster.MonsterLevel, monster.ArmorClass, monster.ToHit, monster.MinDamage, monster.MaxDamage,
                        monster.PositionX, monster.PositionY, monster.HitPointsQ6, monster.NativeMeleeCursor }).ToArray();
                writer.WriteLine(JsonSerializer.Serialize(new { Tick = tick, player.LevelId, player.PositionX, player.PositionY,
                    player.Life, player.LifeMaximum, player.CombatMode, player.CurrentAction,
                    Damage = events?.Events.Where(item => item.Damage is not null).Select(item => item.Damage.ToString()).ToArray(), Nearby = nearby }));
                hits += events?.Events.Count(item => item.Damage?.TargetEntityId == participant.EntityId) ?? 0;
            }
            previousLife = player.Life;
        }
        Assert.True(nextCommand > 0);
        output.WriteLine($"Replayed {name}: {nextCommand} matching receipts, {hits} damage events; trace {path}.");
    }
}
