using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void NativePopulationDriverRequiresASeparateFreshHostAndBoundPhaseEvidence()
    {
        RunLauncherFixture("""
            $profile = Join-Path $fixtureRoot '.local/native-item-route-integrated-20261013/native-profile-r3'
            $metadata = Join-Path $profile 'cathedral-native-population-playtest.json'
            $profileHash = 'A992857810C51CE2A802588D8F3386D94D4C6AA44127394553D1E797B9F82FC1'
            $adapter = 'devilution.diablo.cathedral-native-population.v1'
            $identity = @{
                ContentHash=('a' * 64); RulesetHash=('b' * 64); ProfileHash=$profileHash; ContentTreeHash=('c' * 64)
                PopulationTreeHash=('d' * 64); RuntimeTreeHash=('e' * 64)
                ProfileKind='cathedral-native-population-playtest'; AdapterId=$adapter
            }
            Write-FixtureFile $metadata (@{
                adapterId=$adapter; nativePopulation=$true; nativePopulationClaim=$false
                populationPolicy='original-diablo-single-player-normal-rogue-l1-main'; contentManifestHash=$identity.ContentHash
                packFileHash=$identity.ContentTreeHash; populationPackFileHash=$identity.PopulationTreeHash
                runtimePackFileHash=$identity.RuntimeTreeHash; populationMetadataFingerprint=('f' * 64)
            } | ConvertTo-Json)
            function Get-FileHash([string]$LiteralPath, [string]$Algorithm) {
                Assert-Case ($LiteralPath -eq $metadata -and $Algorithm -eq 'SHA256') 'The driver hashed the wrong profile artifact.'
                # The reviewed private profile is unavailable to unit tests. Keep its pin and substitute the file digest.
                return @{ Hash=$profileHash }
            }
            Write-FixtureFile (Join-Path $fixtureRoot 'godot-client/run-local-client.ps1') @'
            param([string]$SessionDirectory, [string]$AcceptancePhase, [string]$PersistenceMode,
                [string]$CathedralNativeProfileDirectory, [switch]$Headless, [string]$GodotExecutable, [int]$QuitAfterSeconds)
            Assert-Case ($Headless -and $PersistenceMode -eq 'cohort' -and $CathedralNativeProfileDirectory -eq $profile -and
                (Split-Path $SessionDirectory -Parent) -eq (Join-Path $profile 'sessions')) 'Native driver lost its explicit headless cohort child.'
            $state.Events.Add($AcceptancePhase)
            $resume = $AcceptancePhase -eq 'CathedralNativeResume'
            $child = if ($resume) { 2 } else { 1 }
            $process = $identity.Clone()
            $process += @{
                PersistenceMode='cohort'; HostPersistence='complete cohort'
                HostProcessId=$child; HostStartedUtc="host-$child"
                Clients=@(@{ProcessId=$child + 10; StartedUtc="client-$child"})
            }
            if ($resume -and $state.Mutation -eq 'reuse-host') { $process.HostProcessId = 1; $process.HostStartedUtc = 'host-1' }
            if ($resume -and $state.Mutation -eq 'reuse-client') { $process.Clients[0] = @{ProcessId=11; StartedUtc='client-1'} }
            if ($resume -and $state.Mutation -eq 'client-count') {
                $process.Clients += @{ProcessId=13; StartedUtc='client-3'}
            }
            if ($resume -and $state.Mutation -in @($identity.Keys)) { $process[$state.Mutation] = '0' * 64 }
            $phase = $AcceptancePhase.ToLowerInvariant()
            Write-FixtureFile (Join-Path $SessionDirectory "$phase-processes.json") ($process | ConvertTo-Json)
            if (($resume -and $state.Mutation -eq 'missing-resume') -or (-not $resume -and $state.Mutation -eq 'missing-journey')) { return }
            $evidence = @{ Passed=$true; NativePopulation=@{Passed=$true}; Visible=$false; Mode='SinglePlayer'
                ContentHash=$identity.ContentHash; RulesetHash=$identity.RulesetHash; EntityId=2; ClassId=1; LevelId=99 }
            if ($resume -and $state.Mutation -eq 'failed-resume') { $evidence.Passed = $false }
            if (-not $resume -and $state.Mutation -eq 'untyped-journey') { $evidence.Passed = 'true' }
            if ($resume -and $state.Mutation -eq 'failed-population') { $evidence.NativePopulation.Passed = $false }
            Write-FixtureFile (Join-Path $SessionDirectory "$phase.json") ($evidence | ConvertTo-Json)
            '@
            $rows = @(
                @{ Name='reuse native host'; Mutation='reuse-host'; Reason='did not start a fresh authoritative host' },
                @{ Name='reuse native client'; Mutation='reuse-client'; Reason='reused a client process identity' },
                @{ Name='missing native participant'; Mutation='client-count'; Reason='expected client count' },
                @{ Name='missing journey evidence'; Mutation='missing-journey'; Reason='separate journey and resume evidence' },
                @{ Name='missing resume evidence'; Mutation='missing-resume'; Reason='separate journey and resume evidence' },
                @{ Name='untyped journey success'; Mutation='untyped-journey'; Reason='cold-resume acceptance evidence did not pass' },
                @{ Name='failed resume'; Mutation='failed-resume'; Reason='cold-resume acceptance evidence did not pass' },
                @{ Name='failed population resume'; Mutation='failed-population'; Reason='cold-resume acceptance evidence did not pass' },
                @{ Name='valid identity and phase proof reach player bounds'; Reason='player level ID' }
            )
            $rows += @(foreach ($field in @($identity.Keys | Sort-Object)) {
                @{ Name="changed native $field"; Mutation=$field; Reason="changed its pinned $field identity" }
            })
            foreach ($row in $rows) {
                $row.Run = {
                    param($case)
                    $state.Mutation = $case.Mutation
                    $driver = Join-Path $fixtureRoot 'tools/test-godot-session.ps1'
                    Assert-CaseRejected { & $driver -CathedralNativeProfileDirectory $profile -PersistenceMode cohort } $case.Reason
                    Assert-Case (($state.Events -join ',') -eq 'CathedralNativeJourney,CathedralNativeResume') 'Native driver did not open separate journey and resume phases.'
                }
            }
            Invoke-LauncherCases $rows
            """);
    }

    [Fact]
    public void PinnedNativePopulationBindsTheSceneAndProcessProofToTheProfile()
    {
        RunLauncherFixture("""
            $profile = Join-Path $fixtureRoot '.local/native-item-route-integrated-20261013/native-profile-r3'
            $metadata = Join-Path $profile 'cathedral-native-population-playtest.json'
            Write-FixtureFile $metadata '{}'
            # Only replace loading the private compiled profile. The real session, host, and scene bindings still run.
            $loadFixture = @'
            ([string]$Directory, [string]$Session) {
                Assert-Case ($Directory -eq $profile) 'The launcher selected another native profile.'
                return @{
                    ContentRoot=(Join-Path $Directory 'content'); PopulationRoot=(Join-Path $Directory 'population')
                    RuntimeRoot=(Join-Path $Directory 'runtime'); MetadataPath=$metadata
                    MetadataHash=('c' * 64); ContentTreeHash=('d' * 64); PopulationTreeHash=('e' * 64); RuntimeTreeHash=('f' * 64)
                    Metadata=@{ ContentId='godevilution.fixture'; ContentVersion='0.1.0'; ContentManifestHash=('a' * 64);
                        adapterId='devilution.diablo.cathedral-native-population.v1' }
                }
            }
            '@
            Set-FixtureFunction (Join-Path $fixtureRoot 'godot-client/LocalClient.ProfileHelpers.ps1') Get-CathedralNativePopulationProfile $loadFixture
            Invoke-LauncherCases @(
                @{ Name='native profile marker, scene metadata and admitted host identity'; Run={
                    $launcher = Join-Path $fixtureRoot 'godot-client/run-local-client.ps1'
                    $root = Join-Path $profile ('sessions/' + (Split-Path $session -Leaf))
                    $state.Mutation = 'no-scene-evidence'
                    Assert-CaseRejected {
                        & $launcher -GodotExecutable $fakeEngine -CathedralNativeProfileDirectory $profile -Headless -PersistenceMode cohort -SessionDirectory $root -AcceptancePhase CathedralNativeJourney
                    } 'did not emit acceptance evidence'
                    $process = Get-Content -LiteralPath (Join-Path $root 'cathedralnativejourney-processes.json') -Raw | ConvertFrom-Json
                    $launch = $state.Clients[0].Environment
                    Assert-Case ($launch.GODEVILUTION_CATHEDRAL_NATIVE_PROFILE -eq $metadata -and
                        $launch.DEVILUTION_CHARACTER_CLASS_ID -eq '1' -and
                        $process.ProfileKind -eq 'cathedral-native-population-playtest' -and
                        $process.AdapterId -eq 'devilution.diablo.cathedral-native-population.v1' -and
                        $process.ContentHash -eq ('a' * 64) -and $process.RulesetHash -eq ('b' * 64) -and
                        $process.ProfileHash -eq ('c' * 64) -and $process.ContentTreeHash -eq ('d' * 64) -and
                        $process.PopulationTreeHash -eq ('e' * 64) -and $process.RuntimeTreeHash -eq ('f' * 64)) 'Native population evidence did not bind its profile to the launched Rogue and host.'
                }}
            )
            """);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void GodotDriverUsesTheSelectedPreviewAndFreshMultiplayerProcesses()
    {
        RunLauncherFixture("""
            $driver = Join-Path $fixtureRoot 'tools/test-godot-session.ps1'
            $rows = @(
                @{ Name='lifecycle create and resume'; Flag='Lifecycle'; First='Lifecycle'; Second='LifecycleResume'; Clients=1; Seed='5' },
                @{ Name='portal preview create and resume'; Flag='TownLoop'; First='TownLoop'; Second='TownLoopResume'; Clients=1; Seed='0' },
                @{ Name='two-player create and cold resume'; Flag='Multiplayer'; First='MultiplayerCreate'; Second='MultiplayerResume'; Clients=2; Seed='0' }
            )
            foreach ($row in $rows) {
                $row.Run = {
                    param($case)
                    $options = @{ GodotExecutable=$fakeEngine }
                    $options[$case.Flag] = $true
                    & $driver @options | Out-Null
                    Assert-Case ($state.Hosts.Count -eq 2 -and $state.Clients.Count -eq (2 * $case.Clients)) 'Create/resume did not start two independent sets of children.'
                    Assert-Case (@($state.Hosts | Where-Object { (Get-FixtureArgument $_.Arguments '--random-seed') -eq $case.Seed }).Count -eq 2) 'Driver changed the selected preview seed.'
                    Assert-Case (@($state.Clients | Where-Object { $_.Environment.GODEVILUTION_ACCEPTANCE_PHASE -eq $case.First }).Count -eq $case.Clients -and
                        @($state.Clients | Where-Object { $_.Environment.GODEVILUTION_ACCEPTANCE_PHASE -eq $case.Second }).Count -eq $case.Clients) 'Driver changed the create/resume phases or client count.'
                    $scenes = @($state.Children | Where-Object Role -eq 'scene')
                    Assert-Case (@($scenes.Id | Sort-Object -Unique).Count -eq $scenes.Count) 'Resume reused a playing client process.'
                    if ($case.Flag -eq 'TownLoop') {
                        Assert-Case (@($state.Clients | Where-Object { $_.Environment.GODEVILUTION_PORTAL_PREVIEW -eq '1' }).Count -eq 2) 'Town-loop driver skipped the portal preview.'
                    }
                }
            }
            Invoke-LauncherCases $rows
            """);
    }
}

