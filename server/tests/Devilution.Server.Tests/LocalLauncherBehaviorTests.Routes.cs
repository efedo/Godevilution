using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void NativeLauncherRoutesAndOwnsOnlyItsProcesses()
    {
        RunLauncherFixture("""
            $launcher = Join-Path $fixtureRoot 'run-authoritative-client.ps1'
            $bridge = Join-Path $fixtureRoot 'tools/run-native-acceptance.ps1'
            function Assert-NativeLaunch([bool]$IsAcceptance, [string]$Capture) {
                Assert-Case (($state.Events -join ',') -eq 'build-native,build-host,start-host,start-native') 'Both builds must precede the native launch.'
                $hostArgs = $state.Hosts[0].Arguments
                Assert-Case ((@($hostArgs -eq '--game-mode').Count -eq 1) -and
                    (Get-FixtureArgument $hostArgs '--game-mode') -eq 'single-player' -and
                    (Get-FixtureArgument $hostArgs '--command-scheduling') -eq 'clock-gated' -and
                    (Get-FixtureArgument $hostArgs '--starting-level') -eq '0' -and
                    (Get-FixtureArgument $hostArgs '--content-overlay') -eq (Join-Path $fixtureRoot 'server/content/native-start')) 'Incorrect native host arguments.'
                Assert-Case ($state.Hosts[0].Hidden) 'The host must start hidden.'
                $client = $state.Clients[0].Arguments
                Assert-Case ($client -contains '--diablo' -and $client -notcontains '--hellfire' -and
                    $client -contains '--log-to-file') 'The native client must use the base game and log its output.'
                Assert-Case ($state.Children[1].WaitMilliseconds -eq 250 -and $state.Children[0].Killed) 'The launcher did not retain child ownership before waiting.'
                $processes = Get-Content -LiteralPath (Join-Path $Capture 'processes.json') -Raw | ConvertFrom-Json
                Assert-Case ($processes.clientPid -eq $state.Children[1].Id -and $processes.serverPid -eq $state.Children[0].Id -and
                    $processes.clientStartedUtc -and $processes.serverStartedUtc -and
                    $processes.clientEndedUtc -and $processes.clientExitCode -eq 0) 'The process record omitted owned child identities or the terminal result.'
                Assert-Case ((Get-FixtureArgument $client '--authoritative-resume-token') -eq
                    (Join-Path (Split-Path (Get-FixtureArgument $hostArgs '--save-root') -Parent) 'resume-token.txt')) 'Host saves and the client bookmark are not paired.'
                if ($IsAcceptance) {
                    Assert-Case ((Get-FixtureArgument $hostArgs '--random-seed') -eq '0' -and
                        (Get-FixtureArgument $client '--save-dir') -eq (Join-Path $session 'native-save') -and
                        (Get-FixtureArgument $client '--config-dir') -eq (Join-Path $session 'native-config')) 'Acceptance saves, graphics config, and seed must be isolated.'
                } else {
                    Assert-Case ($client -notcontains '--save-dir' -and $client -notcontains '--config-dir' -and
                        $hostArgs -notcontains '--random-seed') 'Interactive native launch changed normal saves, config, or seed.'
                }
            }

            Invoke-LauncherCases @(
                @{ Name='native interactive single-player'; Run={
                    & $launcher | Out-Null
                    $capture = Split-Path $state.Hosts[0].Log -Parent
                    Assert-NativeLaunch $false $capture
                }},
                @{ Name='native acceptance create and resume'; Run={
                    & $bridge -SessionDirectory $session | Out-Null
                    Assert-NativeLaunch $true $session
                    Assert-Case (-not $env:GODEVILUTION_NATIVE_ACCEPTANCE_DIRECTORY -and -not $env:GODEVILUTION_NATIVE_ACCEPTANCE_RESUME) 'The wrapper leaked acceptance environment.'
                    $marker = Get-Content -LiteralPath (Join-Path $session 'native-acceptance-profile.json') -Raw | ConvertFrom-Json
                    Assert-Case ($marker.ContentProfile -eq 'godevilution.native-start@0.1.0' -and
                        ([IO.File]::ReadAllText((Join-Path $session 'native-config/diablo.ini')).Contains('Fullscreen=0'))) 'Native test content or isolated window settings changed.'
                    Write-FixtureFile (Join-Path $session 'resume-token.txt') 'test-token'
                    Write-FixtureFile (Join-Path $session 'save/1.session.json') '{}'
                    $state.Events.Clear(); $state.Hosts.Clear(); $state.Clients.Clear(); $state.Children.Clear()
                    $env:GODEVILUTION_NATIVE_ACCEPTANCE_DIRECTORY = 'parent-value'
                    $env:GODEVILUTION_NATIVE_ACCEPTANCE_RESUME = 'parent-resume'
                    & $bridge -SessionDirectory $session -Resume | Out-Null
                    $capture = Split-Path $state.Hosts[0].Log -Parent
                    Assert-NativeLaunch $true $capture
                    Assert-Case ($capture -ne $session -and (Split-Path $capture -Parent) -eq $session) 'Resume mixed its process evidence with the create run.'
                    Assert-Case ($env:GODEVILUTION_NATIVE_ACCEPTANCE_DIRECTORY -eq 'parent-value' -and
                        $env:GODEVILUTION_NATIVE_ACCEPTANCE_RESUME -eq 'parent-resume') 'The wrapper did not restore the parent environment.'
                    Assert-Case (([IO.File]::ReadAllText((Join-Path $session 'resume-token.txt'))) -eq 'test-token') 'Resume changed the prior bookmark.'
                }},
                @{ Name='native create refuses existing root before build'; Run={
                    [void][IO.Directory]::CreateDirectory($session)
                    Assert-CaseRejected { & $bridge -SessionDirectory $session } 'requires a new directory'
                    Assert-Case ($state.Events.Count -eq 0) 'A rejected acceptance root started a build or process.'
                }},
                @{ Name='native mode and scheduling gate precede scene'; Run={
                    foreach ($mutation in @('host-mode', 'host-scheduling')) {
                        Reset-LauncherFixture
                        $state.Mutation = $mutation
                        $reason = if ($mutation -eq 'host-mode') { 'instead of SinglePlayer' } else { 'Unexpected command scheduling' }
                        Assert-CaseRejected { & $launcher } $reason
                        Assert-Case ($state.Clients.Count -eq 0 -and $state.Children.Count -eq 1 -and $state.Children[0].Killed) "Native $mutation started a scene or left a host."
                    }
                }},
                @{ Name='interrupted native wait cleans both owned children'; Run={
                    $state.Mutation = 'native-wait'
                    Assert-CaseRejected { & $launcher } 'synthetic interrupted wait'
                    Assert-Case ($state.Children.Count -eq 2 -and @($state.Children | Where-Object Killed).Count -eq 2) 'The interrupted wait leaked a child.'
                }}
            )
            """);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void GodotRoutesKeepOrdinaryProfilesIsolatedAndBuildBeforeLaunching()
    {
        RunLauncherFixture("""
            $env:LOCALAPPDATA = Join-Path $fixtureRoot 'no-engine-on-path'
            $routes = @(
                @{ Name='normal authored launch'; Script='run-godot-client.ps1'; Args=@{AuthoredContent=$true}; Leaf='godot'; Overlays=@(); Seed=$null; Clients=1 },
                @{ Name='Town preview'; Script='run-godot-preview.ps1'; Args=@{}; Leaf='godot-preview'; Overlays=@('town-loop-preview'); Seed='0'; Clients=1 },
                @{ Name='portal preview'; Script='run-godot-portal-preview.ps1'; Args=@{}; Leaf='godot-portal-preview'; Overlays=@('town-loop-preview','town-portal-preview'); Seed='0'; Clients=1; Flag='GODEVILUTION_PORTAL_PREVIEW' },
                @{ Name='lifecycle preview'; Script='run-godot-lifecycle-preview.ps1'; Args=@{}; Leaf='godot-lifecycle-preview'; Overlays=@('town-lifecycle-preview'); Seed='5'; Clients=1; Flag='GODEVILUTION_LIFECYCLE_PREVIEW' },
                @{ Name='multiplayer'; Script='run-godot-multiplayer.ps1'; Args=@{}; Leaf='godot-multiplayer'; Overlays=@(); Seed='0'; Clients=2 }
            )
            # The inner script still discovers and resolves the executable. Only its child start is mocked.
            function Get-Command([string]$Name, $CommandType) {
                if ($Name -like 'Godot_v*') { return @{ Source = $fakeEngine } }
                Microsoft.PowerShell.Core\Get-Command @PSBoundParameters
            }
            foreach ($route in $routes) {
                $route.Run = {
                    param($row)
                    $env:DEVILUTION_RESUME_TOKEN_PATH = 'parent-bookmark'
                    $env:GODEVILUTION_PERFORMANCE_PARTICIPANTS = '4'
                    $env:GODEVILUTION_CATHEDRAL_NATIVE_PROFILE = 'inherited-native-profile'
                    $arguments = $row.Args
                    & (Join-Path $fixtureRoot $row.Script) @arguments | Out-Null
                    Assert-Case ($state.Hosts.Count -eq 1 -and $state.Clients.Count -eq $row.Clients) 'Wrong process count for the profile.'
                    $expectedMode = if ($row.Clients -eq 2) { 'multiplayer' } else { 'single-player' }
                    $expectedSession = Join-Path $fixtureRoot ('.local/' + $row.Leaf)
                    $hostArgs = $state.Hosts[0].Arguments
                    Assert-Case (@($hostArgs -eq '--game-mode').Count -eq 1 -and
                        (Get-FixtureArgument $hostArgs '--game-mode') -eq $expectedMode -and
                        (Get-FixtureArgument $hostArgs '--command-scheduling') -eq 'clock-gated' -and
                        (Get-FixtureArgument $hostArgs '--save-root') -eq ($expectedSession + '/save') -and
                        (Get-FixtureArgument $hostArgs '--random-seed') -eq $row.Seed -and
                        (Get-FixtureArgument $hostArgs '--test-participant') -eq $null -and
                        @($hostArgs | Where-Object { $_ -in @('--starting-gold', '--starting-life', '--starting-mana') }).Count -eq 0) 'The selected mode, seed, or save root is wrong.'
                    $overlays = @(for ($index = 0; $index -lt $hostArgs.Count; $index++) {
                        if ($hostArgs[$index] -eq '--content-overlay') { Split-Path $hostArgs[$index + 1] -Leaf }
                    })
                    Assert-Case (($overlays -join ',') -ceq ($row.Overlays -join ',')) 'The profile loaded unexpected content overlays or precedence.'
                    Assert-Case (($state.Events -join ',') -eq ('build-host,import,build-client,start-host' + (',start-scene' * $row.Clients))) 'The stage must import and build before the host starts.'
                    for ($slot = 1; $slot -le $row.Clients; $slot++) {
                        $client = $state.Clients[$slot - 1]
                        $directory = if ($row.Clients -eq 2) { Join-Path $expectedSession "player-$slot" } else { $expectedSession }
                        $localSlot = if ($row.Clients -eq 2) { [string]$slot } else { $null }
                        Assert-Case ($client.Environment.DEVILUTION_RESUME_TOKEN_PATH -eq (Join-Path $directory 'resume-token.txt') -and
                            $client.Environment.GODEVILUTION_LOCAL_PLAYER -eq $localSlot -and
                            -not $client.Hidden -and $client.Arguments -notcontains '--max-fps' -and
                            -not $client.Environment.GODEVILUTION_QUIT_AFTER_SECONDS -and
                            -not $client.Environment.GODEVILUTION_ACCEPTANCE_PHASE -and
                            -not $client.Environment.GODEVILUTION_CATHEDRAL_NATIVE_PROFILE -and
                            -not $client.Environment.GODEVILUTION_PERFORMANCE_PARTICIPANTS) 'The client profile did not keep its own bookmark and normal window settings.'
                        Assert-Case ((Get-FixtureArgument $client.Arguments '--path') -ne
                            (Join-Path $fixtureRoot 'godot-client/Devilution.Client')) 'The playing client was not staged.'
                        if ($row.Flag) { Assert-Case ($client.Environment[$row.Flag] -eq '1') 'Preview flag was not passed to the scene.' }
                    }
                    Assert-Case ($state.Children.Where({ $_.Role -eq 'host' })[0].Killed -and
                        @($state.Children | Where-Object { -not $_.HasExited }).Count -eq 0) 'A launcher child survived cleanup.'
                    Assert-Case ($env:DEVILUTION_RESUME_TOKEN_PATH -eq 'parent-bookmark' -and
                        $env:GODEVILUTION_PERFORMANCE_PARTICIPANTS -eq '4' -and
                        $env:GODEVILUTION_CATHEDRAL_NATIVE_PROFILE -eq 'inherited-native-profile') 'The launcher changed inherited settings.'
                }
            }
            Invoke-LauncherCases $routes
            """);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void GodotLauncherRejectsFalsePassProcessAndSceneEvidence()
    {
        RunLauncherFixture("""
            $inner = Join-Path $fixtureRoot 'godot-client/run-local-client.ps1'
            $rows = @(
                @{ Name='missing import log'; Mutation='no-import-log'; Reason='did not produce its log'; Started=$false },
                @{ Name='wrong host mode'; Mutation='host-mode'; Reason='Unexpected server mode'; Started=$false },
                @{ Name='wrong command scheduling'; Mutation='host-scheduling'; Reason='Unexpected command scheduling'; Started=$false },
                @{ Name='wrong persistence mode'; Mutation='host-persistence'; Reason='Unexpected server persistence mode'; Started=$false },
                @{ Name='missing scene evidence'; Mutation='no-scene-evidence'; Reason='did not emit acceptance evidence'; Started=$true },
                @{ Name='unsuccessful scene evidence'; Mutation='unpassed-scene'; Reason='failed identity/mode validation'; Started=$true },
                @{ Name='wrong scene mode'; Mutation='scene-mode'; Reason='failed identity/mode validation'; Started=$true },
                @{ Name='wrong scene content'; Mutation='scene-content'; Reason='failed identity/mode validation'; Started=$true },
                @{ Name='wrong scene ruleset'; Mutation='scene-ruleset'; Reason='failed identity/mode validation'; Started=$true },
                @{ Name='missing authoritative checkpoint'; Mutation='no-checkpoint'; Reason='did not produce an authoritative checkpoint'; Started=$true },
                @{ Name='missing second multiplayer checkpoint'; Mutation='one-checkpoint'; Reason='one authoritative character checkpoint per client'; Started=$true; Multiplayer=$true },
                @{ Name='duplicate multiplayer bookmark'; Mutation='same-bookmark'; Reason='distinct private resume bookmarks'; Started=$true; Multiplayer=$true },
                @{ Name='stale multiplayer phase marker'; Reason='fresh phase markers'; Started=$false; Multiplayer=$true; Stale=$true }
            )
            foreach ($row in $rows) {
                $row.Run = {
                    param($case)
                    $state.Mutation = $case.Mutation
                    $options = @{ GodotExecutable=$fakeEngine; SessionDirectory=$session; Headless=$true; AcceptancePhase='Create' }
                    if ($case.Multiplayer) { $options.Multiplayer=$true; $options.AcceptancePhase='MultiplayerCreate' }
                    if ($case.Stale) { Write-FixtureFile (Join-Path $session 'player-1/multiplayercreate-old.json') '{}' }
                    Assert-CaseRejected { & $inner @options } $case.Reason
                    Assert-Case (($state.Clients.Count -gt 0) -eq $case.Started) 'Rejection occurred on the wrong side of scene startup.'
                    Assert-Case (@($state.Children | Where-Object { -not $_.HasExited }).Count -eq 0) 'Rejection left an owned process live.'
                }
            }
            Invoke-LauncherCases $rows
            """);
    }

    private static void RunLauncherFixture(string body)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var sourceRoot = FindRepositoryRoot();
        var fixtureRoot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "launch-" + Guid.NewGuid().ToString("N")));
        try {
            var fixture = Path.Combine(sourceRoot, "server/tests/Devilution.Server.Tests/LauncherPolicyFixture.ps1");
            var script = $$"""
                $ErrorActionPreference = 'Stop'
                $sourceRoot = {{QuotePowerShell(sourceRoot)}}
                $fixtureRoot = {{QuotePowerShell(fixtureRoot.FullName)}}
                $fixtureAssembly = {{QuotePowerShell(typeof(LocalLauncherBehaviorTests).Assembly.Location)}}
                $protocolAssembly = {{QuotePowerShell(typeof(Devilution.Protocol.V1.Command).Assembly.Location)}}
                Get-ChildItem Env: | Where-Object Name -Like 'GODEVILUTION_*' | ForEach-Object {
                    [Environment]::SetEnvironmentVariable($_.Name, $null, 'Process')
                }
                $env:TEMP = [IO.Directory]::CreateDirectory((Join-Path $fixtureRoot 'temp')).FullName
                $env:TMP = $env:TEMP
                $env:APPDATA = [IO.Directory]::CreateDirectory((Join-Path $fixtureRoot 'settings')).FullName
                $env:LOCALAPPDATA = $env:APPDATA
                . {{QuotePowerShell(fixture)}}
                Initialize-LauncherFixture
                {{body}}
                """;
            var output = RunPowerShell(script);
            foreach (var line in output.Split('\n').Where(line => line.StartsWith("CASE ", StringComparison.Ordinal)))
                TestContext.Current.TestOutputHelper?.WriteLine(line.TrimEnd());
            Assert.Empty(Directory.EnumerateDirectories(Path.Combine(fixtureRoot.FullName, "temp"), "Godevilution-Godot-*"));
        } finally {
            fixtureRoot.Delete(recursive: true);
        }
    }
}

