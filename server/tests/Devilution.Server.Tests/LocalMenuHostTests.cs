using System.Reflection;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Xunit;

namespace Devilution.Server.Tests;

/** Production host binaries and the same launch recipe and transport as the Godot menu. */
public sealed class LocalMenuHostTests
{
    [Fact]
    [Trait("Category", "Slow")]
    public async Task SaveRequiresPauseAndLoadsTheSavedWorldOrStartsFreshWithTheSavedHero()
    {
        var root = Directory.CreateTempSubdirectory("c2-host-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(55));
        var token = timeout.Token;
        try {
            var roster = new LocalHeroRoster(root);
            var hero = roster.Create("TestRogue", 1, GameMode.SinglePlayer);
            using var lease = roster.Lease(hero);
            var save = roster.SavePath(hero);
            var recipe = Recipe(root);
            var defaults = Defaults();
            const GameDifficulty difficulty = GameDifficulty.Nightmare;
            string savedItem;
            ulong savedTick;
            (int X, int Y) initialPosition, savedPosition;
            await using (var host = await LocalMenuHost.StartAsync(recipe, defaults, hero, save, LocalGameStart.New,
                difficulty, "", "", root, token)) {
                await using var client = new AuthoritativeClient(host.Connection);
                await client.ConnectAsync(token);
                Assert.True(client.CanPauseSession);
                Assert.True(client.CanSaveGame);
                var first = await PollSnapshot(client, _ => true, token);
                Assert.Equal(difficulty, first.Difficulty);
                Assert.Equal(hero.Name, first.Players[0].CharacterName);
                savedItem = first.Players[0].Equipment.First(item => item.State is not null).State!.ToString();
                initialPosition = (first.Players[0].PositionX, first.Players[0].PositionY);
                var queued = client.QueueRealtime(new Command { MoveRequested = new MoveRequested { DirectionY = 1 } }, first.Tick);
                var immediatePause = await client.RequestSessionMenuAsync(SessionMenuOperation.Pause, token);
                Assert.True(immediatePause.Accepted);
                Assert.True(immediatePause.Paused);
                Assert.Equal(0, client.PendingCommandCount);
                var queuedReceipt = Assert.Single(client.DrainMessages()
                    .SelectMany(message => message.Acknowledgement?.Results.AsEnumerable() ?? [])
                    .Where(result => result.ClientSequence == queued));
                Assert.Contains(queuedReceipt.Status, new[] { CommandStatus.Accepted, CommandStatus.Rescheduled });
                Assert.True(queuedReceipt.AppliedTick <= immediatePause.EffectiveTick);
                Assert.True((await client.RequestSessionMenuAsync(SessionMenuOperation.Resume, token)).Accepted);
                var moved = await PollSnapshot(client, snap => snap.Players[0].PositionY == initialPosition.Y + 1
                    && snap.Players[0].CombatMode == PlayerCombatMode.Stand, token);
                savedPosition = (moved.Players[0].PositionX, moved.Players[0].PositionY);
                File.WriteAllBytes(host.AutomapPath, [1, 3, 5]);

                Assert.False((await client.RequestSessionMenuAsync(SessionMenuOperation.SaveGame, token)).Accepted);
                var pause = await client.RequestSessionMenuAsync(SessionMenuOperation.Pause, token);
                Assert.True(pause.Accepted);
                Assert.True(pause.Paused);
                savedTick = pause.EffectiveTick;
                Assert.Equal(savedTick, (await PollSnapshot(client, s => s.Tick >= savedTick, token)).Tick);
                var written = await client.RequestSessionMenuAsync(SessionMenuOperation.SaveGame, token);
                Assert.True(written.Accepted, written.Detail);
                Assert.Equal(savedTick, written.EffectiveTick);
                Assert.True(roster.HasSave(hero));
                var saved = AuthoritativeMenuSave.Read(save);
                Assert.Equal(savedTick, saved.Document.Tick);
                Assert.Equal(AuthoritativeGameDifficulty.Nightmare, saved.Difficulty);
                using var otherWorld = new AuthoritativeCohortStore(Path.Combine(root, "other-world"));
                var originalEntries = Directory.GetFileSystemEntries(otherWorld.RootDirectory);
                Assert.Throws<InvalidDataException>(() => AuthoritativeMenuSave.Read(save, otherWorld,
                    AuthoritativeTcpServer.SessionIdForToken(Guid.NewGuid().ToString("N"))));
                Assert.Equal(originalEntries, Directory.GetFileSystemEntries(otherWorld.RootDirectory));
                var occupied = Path.Combine(otherWorld.RootDirectory, "existing-save");
                File.WriteAllText(occupied, "already in use");
                var error = Assert.Throws<InvalidDataException>(() => AuthoritativeMenuSave.Read(save, otherWorld));
                Assert.Contains("fresh live-world directory", error.Message);
                Assert.Equal("already in use", File.ReadAllText(occupied));
                Assert.False(File.Exists(otherWorld.CheckpointPath));
                Assert.False(File.Exists(Path.Combine(otherWorld.RootDirectory, AuthoritativeWorldSeedStore.FileName)));
                Assert.True((await client.RequestSessionMenuAsync(SessionMenuOperation.Resume, token)).Accepted);
                Assert.True((await PollSnapshot(client, s => s.Tick > savedTick, token)).Tick > savedTick);
            }

            await using (var restored = await LocalMenuHost.StartAsync(recipe, defaults, hero, save,
                LocalGameStart.Load, GameDifficulty.Normal, "", "", root, token)) {
                await using var client = new AuthoritativeClient(restored.Connection);
                await client.ConnectAsync(token);
                var loaded = await PollSnapshot(client, _ => true, token);
                Assert.Equal(difficulty, loaded.Difficulty);
                Assert.Equal(savedTick, loaded.Tick);
                Assert.Equal(hero.Name, loaded.Players[0].CharacterName);
                Assert.Equal(savedPosition, (loaded.Players[0].PositionX, loaded.Players[0].PositionY));
                Assert.Equal(new byte[] { 1, 3, 5 }, File.ReadAllBytes(restored.AutomapPath));
                Assert.Contains(loaded.Players[0].Equipment, item => item.State?.ToString() == savedItem);
            }

            await using (var fresh = await LocalMenuHost.StartAsync(recipe, defaults, hero, save,
                LocalGameStart.New, GameDifficulty.Hell, "", "", root, token)) {
                await using var client = new AuthoritativeClient(fresh.Connection);
                await client.ConnectAsync(token);
                var started = await PollSnapshot(client, _ => true, token);
                Assert.Equal(GameDifficulty.Hell, started.Difficulty);
                Assert.Equal(0u, started.Players[0].LevelId);
                Assert.Equal(initialPosition, (started.Players[0].PositionX, started.Players[0].PositionY));
                Assert.False(File.Exists(fresh.AutomapPath));
                Assert.Contains(started.Players[0].Equipment, item => item.State?.ToString() == savedItem);
            }

            Assert.Equal(savedTick, AuthoritativeMenuSave.Read(save).Document.Tick);
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MultiplayerCreationAdvertisesAndEnforcesPasswordWithoutPausingAuthority()
    {
        var root = Directory.CreateTempSubdirectory("c2-multi-").FullName;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var token = timeout.Token;
        try {
            var hero = new LocalHeroRoster(root).Create("JoinHero", 0, GameMode.Multiplayer);
            await using (var host = await LocalMenuHost.StartAsync(Recipe(root), Defaults(), hero, null, LocalGameStart.New,
                GameDifficulty.Normal, "Test Game", "password", root, token)) {
                var listed = Assert.Single(LocalMenuHost.Browse(root, host.Connection.ContentManifestHash));
                Assert.Equal(host.Connection.Port, listed.Port);
                Assert.Equal("Test Game", listed.Name);
                Assert.True(listed.Private);
                await using (var rejected = new AuthoritativeClient(host.Connection with { GamePassword = "wrong" }))
                    await Assert.ThrowsAsync<InvalidDataException>(() => rejected.ConnectAsync(token));

                await using var joined = new AuthoritativeClient(host.Connection);
                await joined.ConnectAsync(token);
                Assert.Equal(GameMode.Multiplayer, joined.ServerGameMode);
                Assert.False(joined.CanPauseSession);
                Assert.False(joined.CanSaveGame);
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => joined.RequestSessionMenuAsync(SessionMenuOperation.Pause, token));
                var first = await PollSnapshot(joined, _ => true, token);
                Assert.True((await PollSnapshot(joined, later => later.Tick > first.Tick, token)).Tick > first.Tick);
            }
            Assert.Empty(Directory.EnumerateFiles(root, "*.json").Where(path =>
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _)));
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task<Snapshot> PollSnapshot(AuthoritativeClient client, Func<Snapshot, bool> filter, CancellationToken token)
    {
        while (true) {
            await client.PollAsync(token);
            foreach (var message in client.DrainMessages())
                if (message.Snapshot is { } snapshot && filter(snapshot))
                    return snapshot;
            await Task.Delay(10, token);
        }
    }

    private static ClientConnectionOptions Defaults()
        => new("127.0.0.1", 6113, "session-menu-test", ProtocolSchemaVersions.IndependentContentAndRulesetIdentity, "");

    private static LocalMenuHostRecipe Recipe(string root)
    {
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "AGENTS.md"))) repository = repository.Parent;
        Assert.NotNull(repository);
        var config = typeof(LocalMenuHostTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var target = OperatingSystem.IsWindows() ? "Devilution.Server.exe" : "Devilution.Server";
        var executable = Path.Combine(repository.FullName, "server", "src", "Devilution.Server", "bin", config, "net10.0", target);
        Assert.True(File.Exists(executable), $"Server test executable missing at {executable}.");
        return new(executable, repository.FullName,
            "--protocol-version 0.2.0 --command-scheduling clock-gated --persistence-mode cohort --command-log false --tick-rate 20 --starting-level 0 --skip-floor-entry-warmup true",
            Path.Combine(root, "live"), SupportsHigherDifficulties: true, SupportsMultiplayer: true);
    }
}
