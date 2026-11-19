using System.Text.Json.Nodes;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class LiveAuthoritativeServerTests
{
    [Fact]
    public async Task AutomaticArrivalAndHeldInputWaitForTheAuthoritativeResume()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var token = deadline.Token;
        using var overlay = new FocusPauseObjectOverlay(FindRepositoryRoot());
        using var server = await StartedServer.StartAsync(token, overlay.Path, startingLevelOverride: 1,
            gameMode: "single-player", commandSchedulingMode: CommandSchedulingMode.ClockGated, passiveMonsters: true);
        await using var client = new AuthoritativeClient(CreateOptions(server, "focus-pause-arrival", requestedClassId: 2));
        await client.ConnectAsync(token);
        var last = (await WaitForMessageAsync(client, message => message.Snapshot is not null)).Snapshot!;
        var door = Assert.Single(last.Objects, row => row.EntityId == 2001);
        for (var step = 0; step < 8 && !AuthoritativeInteractionRange.IsAdjacent(last.Players[0], door.PositionX, door.PositionY); step++) {
            var actor = last.Players[0];
            var dx = Math.Sign(door.PositionX - actor.PositionX);
            var dy = Math.Sign(door.PositionY - actor.PositionY);
            var sequence = client.QueueRealtime(new Command {
                MoveRequested = new() { DirectionX = dx, DirectionY = dy },
            }, last.Tick);
            await client.PollAsync(token);
            var moved = await WaitForAcknowledgementAsync(client, sequence);
            Assert.Contains(moved.Status, new[] { CommandStatus.Accepted, CommandStatus.Rescheduled });
            last = (await WaitForMessageAsync(client, message => message.Snapshot is { } snapshot
                && snapshot.Tick >= moved.AppliedTick && snapshot.Players[0].PositionX == actor.PositionX + dx
                && snapshot.Players[0].PositionY == actor.PositionY + dy
                && AuthoritativePlayerSettlement.IsSettled(snapshot.Players[0], pendingCommandCount: 0))).Snapshot!;
        }
        Assert.True(AuthoritativeInteractionRange.IsAdjacent(last.Players[0], door.PositionX, door.PositionY));
        await using var scene = new Main();
        scene.AttachTravelForTest(client, last);
        try {
            scene.ApproachForTest(door);
            var pause = await client.RequestSessionMenuAsync(SessionMenuOperation.Pause, token);
            Assert.True(pause.Accepted && pause.Paused);
            scene.DriveAutomaticInputForTest();
            await client.PollAsync(token);
            Assert.Equal(0, scene.HeldInputsDriven);
            Assert.True(scene.HasPendingInteractionForTest);
            Assert.Equal(0UL, scene.QueuedTravelSequence);
            Assert.Equal(0, client.PendingCommandCount);

            var resume = await client.RequestSessionMenuAsync(SessionMenuOperation.Resume, token);
            Assert.True(resume.Accepted && !resume.Paused);
            scene.DriveAutomaticInputForTest();
            Assert.Equal(2, scene.HeldInputsDriven);
            Assert.False(scene.HasPendingInteractionForTest);
            Assert.NotEqual(0UL, scene.QueuedTravelSequence);
            await client.PollAsync(token);
            var opened = await WaitForAcknowledgementAsync(client, scene.QueuedTravelSequence);
            Assert.True(opened.Status is CommandStatus.Accepted or CommandStatus.Rescheduled, opened.ToString());
            Assert.True(client.IsConnected);
        } finally {
            scene.DetachTravelForTest();
        }
    }

    // The base map's door is scenery. Give it an ordinary one-use operation for the fixture.
    private sealed class FocusPauseObjectOverlay : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("c3-focus-object-").FullName;

        public FocusPauseObjectOverlay(string repository)
        {
            var content = System.IO.Path.Combine(repository, "server", "content", "base");
            var baseManifest = File.ReadAllText(System.IO.Path.Combine(content, "content-pack.json"));
            var schema = JsonNode.Parse(baseManifest)!["schema"]!.ToJsonString();
            File.WriteAllText(System.IO.Path.Combine(Path, "content-pack.json"), $$"""
                {
                  "formatVersion": 1, "id": "test.focus-pause-arrival", "version": "1",
                  "dependencies": ["devilution.base"], "schema": {{schema}},
                  "overlays": [{ "table": "objects.tsv", "keys": ["entity_id"], "mode": "upsert" }]
                }
                """);
            var rows = File.ReadAllLines(System.IO.Path.Combine(content, "objects.tsv"));
            var columns = rows[0].Split('\t');
            var fixture = rows.Single(row => row.StartsWith("2001\t")).Split('\t');
            fixture[Array.IndexOf(columns, "effect_kind")] = "Heal";
            fixture[Array.IndexOf(columns, "effect_amount")] = "64";
            File.WriteAllLines(System.IO.Path.Combine(Path, "objects.tsv"), [rows[0], string.Join('\t', fixture)]);
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
