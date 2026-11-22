using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void LaunchArgumentGuardsRejectImplicitProfilesAndWorkloads()
    {
        RunLauncherFixture("""
            $driver = Join-Path $fixtureRoot 'tools/test-godot-session.ps1'
            $head = Join-Path $fixtureRoot 'godot-client/run-local-client.ps1'
            $hero = Join-Path $fixtureRoot 'played-hero.json'
            Write-FixtureFile $hero '{}'
            $pinned = Join-Path $fixtureRoot '.local/native-item-route-integrated-20261013/native-profile-r3'
            $rows = @(
                @{ Name='native journey without pinned profile'; Args=@{Headless=$true; PersistenceMode='cohort'; AcceptancePhase='CathedralNativeJourney'}; Reason='requires the pinned' },
                @{ Name='native resume with visible view'; Args=@{PersistenceMode='cohort'; AcceptancePhase='CathedralNativeResume'; CathedralNativeProfileDirectory=$pinned}; Reason='requires a headless' },
                @{ Name='native journey with legacy saves'; Args=@{Headless=$true; AcceptancePhase='CathedralNativeJourney'; CathedralNativeProfileDirectory=$pinned}; Reason='requires its own single-player Rogue cohort' },
                @{ Name='native journey with another profile'; Args=@{Headless=$true; PersistenceMode='cohort'; AcceptancePhase='CathedralNativeJourney'; CathedralNativeProfileDirectory='different'}; Reason='only the pinned native-profile-r3' },
                @{ Name='native driver with legacy saves'; Driver=$true; Args=@{CathedralNativeProfileDirectory=$pinned}; Reason='requires its pinned profile, headless cohort' },
                @{ Name='native driver with visible view'; Driver=$true; Args=@{CathedralNativeProfileDirectory=$pinned; PersistenceMode='cohort'; Visible=$true}; Reason='requires its pinned profile, headless cohort' },
                @{ Name='native driver mixed with journey'; Driver=$true; Args=@{CathedralNativeProfileDirectory=$pinned; PersistenceMode='cohort'; Journey=$true}; Reason='requires its pinned profile, headless cohort' },
                @{ Name='explicit authored Cathedral L1'; Args=@{AcceptancePhase='CathedralJourney'}; Reason='requires an explicit compiled' },
                @{ Name='explicit authored Cathedral depths'; Args=@{AcceptancePhase='CathedralDepthJourney'}; Reason='requires an explicit compiled' },
                @{ Name='explicit authored Cathedral doors'; Args=@{AcceptancePhase='CathedralDoorJourney'}; Reason='requires an explicit compiled' },
                @{ Name='normal launch with acceptance hero'; Args=@{TestParticipantPath=$hero}; Reason='test participant requires' },
                @{ Name='automated launch with no acceptance phase'; Args=@{TestParticipantPath=$hero; Automated=$true; CathedralNativeTownProfileDirectory=$pinned}; Reason='test participant requires' },
                @{ Name='acceptance hero with authored content'; Args=@{TestParticipantPath=$hero; Automated=$true; AcceptancePhase='NativeDepthJourney'}; Reason='test participant requires' },
                @{ Name='missing played hero definition'; Args=@{TestParticipantPath=$hero + '.missing'; Automated=$true; AcceptancePhase='NativeDepthJourney'; CathedralNativeTownProfileDirectory=$pinned}; Reason='test participant requires' },
                @{ Name='Town-loop without a preview'; Args=@{AcceptancePhase='TownLoop'}; Reason='Town-loop acceptance requires' },
                @{ Name='mixed preview and portal preview'; Args=@{PreviewContent=$true; PortalPreviewContent=$true}; Reason='Choose one preview profile' },
                @{ Name='mixed Town-loop and journey driver'; Driver=$true; Args=@{TownLoop=$true; Journey=$true}; Reason='Choose either' },
                @{ Name='multiplayer with preview'; Args=@{Multiplayer=$true; PreviewContent=$true}; Reason='multiplayer profile uses base content' },
                @{ Name='multiplayer acceptance without opt-in'; Args=@{AcceptancePhase='MultiplayerResume'}; Reason='require -Multiplayer' },
                @{ Name='single-player phase in multiplayer'; Args=@{Multiplayer=$true; AcceptancePhase='Resume'}; Reason='single-player phases cannot use it' },
                @{ Name='ordinary launch with a resume baseline'; Args=@{PerformanceResumeBaselinePath=$hero}; Reason='only valid for PerformanceResume' },
                @{ Name='performance resume without a baseline'; Args=@{AcceptancePhase='PerformanceResume'}; Reason='requires an explicit absolute' },
                @{ Name='performance resume in multiplayer'; Args=@{AcceptancePhase='PerformanceResume'; Multiplayer=$true}; Reason='require one Legacy single-player participant' },
                @{ Name='performance create with cohort'; Args=@{AcceptancePhase='PerformanceCreate'; PersistenceMode='cohort'}; Reason='require one Legacy single-player participant' },
                @{ Name='performance create with four players'; Args=@{AcceptancePhase='PerformanceCreate'; PerformanceParticipants=4}; Reason='require one Legacy single-player participant' },
                @{ Name='performance create with content overlay'; Args=@{AcceptancePhase='PerformanceCreate'; PortalPreviewContent=$true}; Reason='require one Legacy single-player participant' },
                @{ Name='performance create with command timing'; Args=@{AcceptancePhase='PerformanceCreate'; CommandTimingTrace=$true}; Reason='require one Legacy single-player participant' },
                @{ Name='performance resume with a different hero'; Args=@{AcceptancePhase='PerformanceResume'; CharacterName='different'}; Reason='require one Legacy single-player participant' },
                @{ Name='four-player performance requires multiplayer'; Args=@{AcceptancePhase='Performance'; PerformanceParticipants=4}; Reason='requires -Multiplayer' },
                @{ Name='ordinary launch cannot request four performance participants'; Args=@{PerformanceParticipants=4}; Reason='only valid for Performance' }
            )
            foreach ($row in $rows) {
                $row.Run = {
                    param($case)
                    $options = $case.Args.Clone()
                    $script = if ($case.Driver) { $driver } else { $head }
                    $options.GodotExecutable = $fakeEngine
                    if (-not $case.Driver) { $options.SessionDirectory = $session }
                    Assert-CaseRejected { & $script @options } $case.Reason
                    Assert-Case ($state.Events.Count -eq 0 -and $state.Children.Count -eq 0) 'Rejection started a build or process.'
                }
            }
            Invoke-LauncherCases $rows

            $startServer = Get-FixtureFunction (Join-Path $fixtureRoot 'godot-client/LocalClient.Server.ps1') Start-SessionServer
            . ([scriptblock]::Create($startServer.Text))
            Invoke-LauncherCases @(
                @{ Name='native acceptance passes the authorized hero definition to the host'; Run={
                    $launch = @{
                        RepositoryRoot = $fixtureRoot; SessionDirectory = $session; CaptureRoot = $session
                        Executable = Join-Path $fixtureRoot 'server/src/Devilution.Server/bin/Debug/net10.0/Devilution.Server.exe'
                        GameMode = 'single-player'; ExpectedGameMode = 'SinglePlayer'; PersistenceMode = 'cohort'
                        TickRateHz = 20; TestParticipantPath = $hero
                    }
                    function Write-GodevilutionTempOwner([string]$Directory, $Process, [switch]$Child) {}
                    function Stop-OwnedLocalProcess($Process) { $Process.Kill() }
                    $started = Start-SessionServer 0 'fixture-host' $launch
                    try {
                        Assert-Case ((Get-FixtureArgument $state.Hosts[0].Arguments '--test-participant') -eq $hero) 'Host did not receive the selected played hero.'
                    } finally {
                        Stop-OwnedLocalProcess $started.Process
                    }
                }}
            )
            """);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void PerformanceLaunchRequiresFreshBoundReadinessAndWorkload()
    {
        RunLauncherFixture("""
            $launcher = Join-Path $fixtureRoot 'godot-client/run-local-client.ps1'
            # Staged build stand-ins reuse two assemblies across cases. The independent
            # runtime-assembly test covers reading MVIDs from real staged images.
            $fixtureMvid = '([byte[]]$Bytes) { return "80b1b1fa-e966-4495-81c3-e28a4ccf81ec" }'
            Set-FixtureFunction (Join-Path $fixtureRoot 'godot-client/LocalClient.ProfileHelpers.ps1') Get-GodotRuntimeAssemblyModuleVersionId $fixtureMvid
            $rows = @(
                @{ Name='nonempty performance root'; Stale=$true; Phase='Performance'; Count=1; Reason='requires a fresh empty session' },
                @{ Name='readiness for the wrong slot'; Phase='Performance'; Count=4; Mutation='wrong-ready'; Reason='invalid readiness evidence'; Started=1 },
                @{ Name='workload for the wrong phase'; Phase='PerformanceCreate'; Count=1; Mutation='wrong-workload'; Reason='did not complete all settled movement rounds'; Started=1 },
                @{ Name='incomplete movement rounds'; Phase='Performance'; Count=1; Mutation='wrong-rounds'; Reason='did not complete all settled movement rounds'; Started=1 },
                @{ Name='one-client create workload requires frame evidence'; Phase='PerformanceCreate'; Count=1; Reason='client-frame-evidence.json'; Started=1 },
                @{ Name='four-client measurement requires frame evidence'; Phase='Performance'; Count=4; Reason='client-frame-evidence.json'; Started=4 }
            )
            foreach ($row in $rows) {
                $row.Run = {
                    param($case)
                    $state.Mutation = $case.Mutation
                    if ($case.Stale) { Write-FixtureFile (Join-Path $session 'prior-evidence.json') '{}' }
                    $options = @{ GodotExecutable=$fakeEngine; SessionDirectory=$session; Headless=$true
                        AcceptancePhase=$case.Phase; PerformanceParticipants=$case.Count; Multiplayer=$case.Count -eq 4 }
                    Assert-CaseRejected { & $launcher @options } $case.Reason
                    Assert-Case ($state.Clients.Count -eq [int]$case.Started) 'Unexpected clients passed the workload readiness boundary.'
                    Assert-Case (-not (Test-Path -LiteralPath (Join-Path $session 'performance-baseline.json'))) 'Partial workload published a baseline.'
                }
            }
            Invoke-LauncherCases $rows
            """);
    }

    [Fact]
    public void PerformanceResumeLaunchUsesOnlyItsBaselineAndOneSlot()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var output = RunGuard(BuildPowerShellHarness(["Start-SceneClient"], """
            $sessionDirectory = Join-Path ([IO.Path]::GetTempPath()) ('resume-route-' + [guid]::NewGuid().ToString('N'))
            $captureRoot = $sessionDirectory
            $clientProject = Join-Path $sessionDirectory 'stage'
            $savedEnvironment = @{}
            $clientRunPolicy = @{ SuppressCrashDialog=$true }
            $persistenceMode = 'legacy'
            $performance = $false
            $performanceResume = $true
            $acceptancePhase = 'PerformanceResume'
            $performanceResumeBaselinePath = Join-Path $sessionDirectory 'saved-baseline.json'
            function New-GodotProcess($Stage, $Arguments, $Environment, $Headless, $Suppress, [switch]$UsePersistentUserData) {
                return @{ Process=@{ Arguments=$Arguments; Settings=$Environment; Stage=$Stage; Persistent=$UsePersistentUserData } }
            }
            try {
                $result = Start-SceneClient 1
                $settings = $result.Process.Settings
                if ($result.Evidence -ne (Join-Path $sessionDirectory 'performance-resume.json') -or
                    $result.Process.Stage -ne 'client-1' -or $result.Process.Persistent -or
                    $result.Process.Arguments -notmatch '--max-fps 60' -or
                    $settings.GODEVILUTION_LOCAL_PLAYER -ne '1' -or $settings.GODEVILUTION_PERFORMANCE_PARTICIPANTS -ne '1' -or
                    $settings.GODEVILUTION_PERFORMANCE_RESUME_BASELINE_PATH -ne $performanceResumeBaselinePath -or
                    $settings.GODEVILUTION_PERFORMANCE_SHARED_DIRECTORY -or $settings.GODEVILUTION_CLIENT_PERFORMANCE_OUTPUT) {
                    throw 'PerformanceResume selected the wrong slot, baseline, evidence file, or measurement mode.'
                }
                'CASE performance resume one measured control with the saved baseline'
            } finally {
                # This fixture creates only the empty session directory.
                if (Test-Path -LiteralPath $sessionDirectory) { [IO.Directory]::Delete($sessionDirectory) }
            }
            """));
        TestContext.Current.TestOutputHelper?.WriteLine(output.Trim());
    }

    [Fact]
    public void MeasurementWrappersUseOneAndFourClientsAndReleaseHostMeasurement()
    {
        RunLauncherFixture("""
            $clientWrapper = Join-Path $fixtureRoot 'tools/measure-godot-client.ps1'
            $hostWrapper = Join-Path $fixtureRoot 'tools/measure-authoritative-host.ps1'
            $stub = Join-Path $fixtureRoot 'godot-client/run-local-client.ps1'
            Invoke-LauncherCases @(
                @{ Name='one and four client measurement routes'; Run={
                    Write-FixtureFile $stub @'
            param([string]$SessionDirectory, [string]$AcceptancePhase, [int]$PerformanceParticipants, [switch]$Multiplayer, [int]$QuitAfterSeconds)
            $state.Clients.Add([pscustomobject]@{
                Directory=$SessionDirectory; Mode=$AcceptancePhase; Count=$PerformanceParticipants; Multiplayer=[bool]$Multiplayer
            })
            '@
                    & $clientWrapper | Out-Null
                    Assert-Case ($state.Clients.Count -eq 2 -and $state.Clients[0].Count -eq 1 -and $state.Clients[1].Count -eq 4 -and
                        -not $state.Clients[0].Multiplayer -and $state.Clients[1].Multiplayer -and
                        @($state.Clients | Where-Object Mode -eq 'Performance').Count -eq 2 -and
                        $state.Clients[0].Directory -ne $state.Clients[1].Directory) 'Measurement did not create independent one- and four-client workloads.'
                }},
                @{ Name='host measurement rejects explicit assembly'; Run={
                    $env:GODEVILUTION_SERVER_ASSEMBLY = 'some other build'
                    function dotnet { throw 'Measurement started despite the assembly override.' }
                    Assert-CaseRejected { & $hostWrapper } 'clear the explicit assembly override'
                    $env:GODEVILUTION_SERVER_ASSEMBLY = $null
                }},
                @{ Name='host measurement uses Release and restores evidence environment'; Run={
                    $env:GODEVILUTION_PERFORMANCE_DIRECTORY = 'parent-output'
                    function dotnet {
                        Assert-Case ($args[0] -eq 'run' -and (Get-FixtureArgument $args '--configuration') -eq 'Release' -and
                            (Get-FixtureArgument $args '--filter-method') -like '*.MeasureStandaloneHostBaseline' -and
                            (Get-FixtureArgument $args '--explicit') -eq 'only' -and
                            $env:GODEVILUTION_PERFORMANCE_DIRECTORY -ne 'parent-output') 'Wrong host measurement configuration.'
                        $state.Events.Add('measured')
                        $global:LASTEXITCODE = 0
                    }
                    & $hostWrapper | Out-Null
                    Assert-Case ($state.Events.Count -eq 1 -and $env:GODEVILUTION_PERFORMANCE_DIRECTORY -eq 'parent-output') 'Measurement failed to restore the prior environment.'
                }}
            )
            """);
    }
}

