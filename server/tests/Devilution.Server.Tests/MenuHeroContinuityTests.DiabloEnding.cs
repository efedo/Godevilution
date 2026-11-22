using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Domain;
using Devilution.Protocol.V1;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class MenuHeroContinuityTests
{
    [Fact]
    public async Task LocalHostShutdownWaitsForTheRemoteWinnersDurableHandoff()
    {
        var roster = new LocalHeroRoster(root);
        var guest = roster.Create("Winner", 0, GameMode.Multiplayer);
        var signingKey = new byte[32];
        signingKey[0] = 42;
        var (module, world) = StartOnDiabloFloor(DiabloGameMode.Multiplayer);
        var hostArchives = Path.Combine(root, "host-archives");
        await using var host = Start("winning-multiplayer", module, archives: hostArchives, signingKey: signingKey);
        using var deadline = Deadline();
        var token = deadline.Token;
        using var heroLease = roster.Lease(guest);
        await using var client = new AuthoritativeClient(Join(host, guest, roster));
        await client.ConnectAsync(token);
        await SnapshotWhen(client, _ => true, token);
        Assert.True(client.CanHandOffMultiplayerHero);
        FinishDiabloDeath(world);
        clocks[host].AdvanceMilliseconds(1000 / TickRate);
        var boundary = await SnapshotWhen(client, snapshot => snapshot.Players[0].CombatMode == PlayerCombatMode.Quit, token);
        Assert.Equal(1U, boundary.Players[0].DiabloKillLevel);

        var shutdown = host.WaitForVictoryHandoffsAsync(TimeSpan.FromSeconds(5), token);
        Assert.False(shutdown.IsCompleted);
        Assert.Null(await roster.LeaveWithHandoffAsync(guest, client, token));
        await shutdown;
        var handoff = ReadExport(roster, guest, signingKey);
        var packed = DiabloCohortCodec.UnpackMenuHero(handoff.Hero.PackedPlayer);
        Assert.Equal(1U, packed.DiabloKillLevel);
    }

    [Fact]
    public async Task HeadlessSoloWinnerCanArchiveTheNativeEndingThroughSaveGame()
    {
        var owner = Guid.NewGuid().ToString("N");
        var slot = Path.Combine(root, "diablo-win.zip");
        var (module, world) = StartOnDiabloFloor(DiabloGameMode.SinglePlayer);
        await using var host = Start("winning-solo", module, multiplayer: false, owner: owner, slot: slot);
        using var deadline = Deadline();
        var token = deadline.Token;
        await using var client = new AuthoritativeClient(Options(host) with { ResumeToken = owner });
        await client.ConnectAsync(token);
        await SnapshotWhen(client, _ => true, token);
        Assert.True(client.CanSaveGame);
        FinishDiabloDeath(world);
        clocks[host].AdvanceMilliseconds(1000 / TickRate);
        var boundary = await SnapshotWhen(client, snapshot => snapshot.Players[0].CombatMode == PlayerCombatMode.Quit, token);
        Assert.Equal(1U, boundary.Players[0].DiabloKillLevel);
        Assert.False((await client.RequestSessionMenuAsync(SessionMenuOperation.SaveGame, token)).Accepted);
        Assert.False(File.Exists(slot));

        Assert.True((await client.RequestSessionMenuAsync(SessionMenuOperation.Pause, token)).Accepted);
        var archived = await client.RequestSessionMenuAsync(SessionMenuOperation.SaveGame, token);
        Assert.True(archived.Accepted, archived.Detail);
        var document = AuthoritativeMenuSave.Read(slot).Document;
        var state = new DiabloCohortCodec().Deserialize(document.SerializedModuleState);
        Assert.True(state.VictoryTriggered);
        Assert.Equal(boundary.NativeDiabloEndingTick, state.NativeDiabloEndingTick);
        Assert.Equal(1U, Assert.Single(state.Participants).Player.DiabloKillLevel);
    }

    private static (StoreSimulationExecutor Module, DiabloWorldState World) StartOnDiabloFloor(DiabloGameMode mode)
    {
        var activation = NativeHellCampaignTestFixture.Activate(0, NativeQuestMode.Full, gameMode: mode);
        var world = activation.Simulation.WorldState;
        var bootstrap = activation.PlayerLoadouts.CreateTemplate("setup", 0, null, null, null,
            startingLevelId: 0, startingPositionX: 24, startingPositionY: 31).CreatePlayer();
        NativeHellCampaignTestFixture.MaterializeFinalFloor(activation.Simulation, bootstrap);
        var template = activation.PlayerLoadouts.CreateTemplate("winning-hero", 0, null, null, null,
            startingLevelId: bootstrap.LevelId, startingPositionX: bootstrap.PositionX, startingPositionY: bootstrap.PositionY);
        return (new StoreSimulationExecutor(activation, template), world);
    }

    private static void FinishDiabloDeath(DiabloWorldState world)
    {
        var boss = world.CombatTargets.Values.Single(world.IsNativeDiablo);
        boss.CancelMovement();
        boss.RestoreHitPointsQ6(0, boss.MaxHitPointsQ6);
        boss.BeginDeathAnimation();
        world.VictoryTriggered = true;
        world.NativeDiabloEndingTick = 1;
    }
}
