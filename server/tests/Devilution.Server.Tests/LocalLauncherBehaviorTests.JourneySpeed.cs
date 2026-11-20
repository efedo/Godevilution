using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void GodotImportCacheReusesPortableOutputsAndInvalidatesOnInputChanges()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var script = BuildPowerShellHarness(
            [
                "Get-ProjectRelativePath", "Assert-NoReparsePoint", "Assert-NoReparseAncestry",
                "Test-IncludeIsolatedProjectEntry", "Get-IsolatedProjectFiles", "Get-ProjectTreeHash", "Read-ProjectXml",
            ],
            """
            . (Join-Path (Split-Path $launcherPath -Parent) 'LocalClient.ImportCache.ps1')
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-ImportCacheTest-' + [guid]::NewGuid().ToString('N'))
            $repositoryRoot = Join-Path $work 'repo'
            $cache = Join-Path $repositoryRoot '.local/godot/import-cache'
            $calls = [pscustomobject]@{ Imports = 0 }
            $inputs = [ordered]@{ 'project.godot' = 'rendering/method=compatibility'; 'assets/manifest.json' = 'a';
                'assets/tile.png' = 'pixels-a'; 'assets/tile.png.import' = 'preset-0' }
            $version = '4.7.2.stable.mono.official.a'
            $pending = '.pending-0123456789abcdef0123456789abcdef'
            function Assert-LockHeld {
                $reader = $null
                try { $reader = [IO.File]::Open((Join-Path $cache '.lock'), 'Open', 'ReadWrite', 'None') }
                catch [IO.IOException] { return }
                finally { if ($null -ne $reader) { $reader.Dispose() } }
                throw 'The cache lock was not held during import or validation.'
            }
            function Import-Stage([string]$Name, [string]$Build = $version, [switch]$Interrupt, [switch]$Disabled) {
                $stage = Join-Path $work "stage-$Name"
                [void][IO.Directory]::CreateDirectory((Join-Path $stage 'assets'))
                foreach ($inputFile in $inputs.GetEnumerator()) {
                    [IO.File]::WriteAllText((Join-Path $stage $inputFile.Key), $inputFile.Value)
                }
                $project = Join-Path $stage 'client.csproj'
                [IO.File]::WriteAllText($project, '<Project Sdk="Godot.NET.Sdk/4.7.1"><PropertyGroup /></Project>')
                $staging = [pscustomobject]@{ SourceHash = Get-ProjectTreeHash $stage
                    DestinationDirectory = $stage; StagedProject = $project }
                Invoke-GodotImportWithCache $repositoryRoot $staging '4.7.2' $Build (-not $Disabled) {
                    if (-not $Disabled) { Assert-LockHeld }
                    $calls.Imports++
                    foreach ($folder in @('imported', 'editor', 'mono')) {
                        [void][IO.Directory]::CreateDirectory((Join-Path $stage ".godot/$folder"))
                    }
                    [IO.File]::WriteAllText((Join-Path $stage '.godot/imported/tile.ctex'), 'imported pixels')
                    [IO.File]::WriteAllText((Join-Path $stage '.godot/uid_cache.bin'), 'UID table')
                    [IO.File]::WriteAllText((Join-Path $stage '.godot/editor/path.cfg'), $stage)
                    [IO.File]::WriteAllText((Join-Path $stage '.godot/mono/Devilution.dll'), 'managed build')
                    [IO.File]::WriteAllText((Join-Path $stage 'assets/tile.png.import'), 'remap=pixels')
                    [IO.File]::WriteAllText((Join-Path $stage 'script.cs.uid'), 'uid://script')
                    [IO.File]::WriteAllText($project, '<Project Sdk="Godot.NET.Sdk/4.7.2"><PropertyGroup /></Project>')
                    if ($Interrupt) { throw 'simulated interrupted editor' }
                } {
                    if (-not $Disabled) { Assert-LockHeld }
                    if ((Read-ProjectXml $project).DocumentElement.GetAttribute('Sdk') -ne 'Godot.NET.Sdk/4.7.2' -or
                        [IO.File]::ReadAllText((Join-Path $stage '.godot/imported/tile.ctex')) -ne 'imported pixels' -or
                        [IO.File]::ReadAllText((Join-Path $stage 'assets/tile.png.import')) -ne 'remap=pixels' -or
                        [IO.File]::ReadAllText((Join-Path $stage 'script.cs.uid')) -ne 'uid://script') {
                        throw 'Missing stage-local SDK or import resource mapping.'
                    }
                }
                return $staging
            }
            try {
                $cold = Import-Stage 'cold'
                if ($cold.Import.Status -ne 'Miss' -or $calls.Imports -ne 1) { throw 'The first stage must import.' }
                [IO.File]::WriteAllText((Join-Path $cache $pending), 'abandoned archive')
                [IO.File]::WriteAllText((Join-Path $cold.DestinationDirectory '.godot/imported/tile.ctex'), 'private runtime output')
                $warm = Import-Stage 'warm'
                if ($warm.Import.Status -ne 'Hit' -or $warm.Import.Key -ne $cold.Import.Key -or
                    $warm.Import.ImportMilliseconds -ne 0 -or $calls.Imports -ne 1 -or
                    (Test-Path (Join-Path $warm.DestinationDirectory '.godot/editor')) -or
                    (Test-Path (Join-Path $warm.DestinationDirectory '.godot/mono')) -or
                    (Test-Path (Join-Path $cache $pending))) {
                    throw 'Reuse must restore just portable data into a different stage and reclaim abandoned writes.'
                }
                $archivePath = Join-Path $cache ($warm.Import.Key + '.zip')
                [IO.File]::WriteAllText($archivePath, 'interrupted archive')
                if ((Import-Stage 'corrupt').Import.Status -ne 'Miss' -or (Import-Stage 'recovered').Import.Status -ne 'Hit') {
                    throw 'An incomplete archive did not trigger a replacement.'
                }

                $failed = $false
                try { Import-Stage 'interrupted' '4.7.2.stable.mono.official.b' -Interrupt }
                catch { if ($_.Exception.Message -ne 'simulated interrupted editor') { throw }; $failed = $true }
                $next = Import-Stage 'new-engine' '4.7.2.stable.mono.official.b'
                if (-not $failed -or $next.Import.Status -ne 'Miss' -or $next.Import.Key -eq $warm.Import.Key) {
                    throw 'A different full engine build reused the cache or an interrupted import was published.'
                }
                $prior = $warm.Import.Key
                $i = 0
                foreach ($name in @('assets/manifest.json', 'project.godot', 'assets/tile.png.import', 'assets/tile.png')) {
                    $inputs[$name] += 'changed'
                    $changed = Import-Stage ('input-' + $i++)
                    if ($changed.Import.Status -ne 'Miss' -or $changed.Import.Key -eq $prior) {
                        throw "The staged import input $name did not invalidate the cache."
                    }
                    $prior = $changed.Import.Key
                }
                if (@(Get-ChildItem -LiteralPath $cache -File -Filter '*.zip').Count -ne 3) {
                    throw 'Unused keys accumulate in the cache.'
                }
                if ((Import-Stage 'uncached' -Disabled).Import.Status -ne 'Disabled') { throw 'Non-acceptance import must bypass reuse.' }
                'PASS'
            } finally {
                $resolved = [IO.Path]::GetFullPath($work)
                $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
                if ([IO.Path]::GetDirectoryName($resolved) -eq $parent -and
                    [IO.Path]::GetFileName($resolved) -cmatch '^Godevilution-ImportCacheTest-[0-9a-f]{32}$') {
                    Remove-Item -LiteralPath $resolved -Recurse -Force
                }
            }
            """);
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact]
    public void TownSmokeLauncherRunsExactlyOneBoundedWarriorPhase()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var script = BuildPowerShellHarness([], """
            $source = Split-Path $launcherPath -Parent
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-TownSmokeTest-' + [guid]::NewGuid().ToString('N'))
            $profile = Join-Path $work 'profile'
            $assets = Join-Path $work 'godot-client/Devilution.Client/assets'
            $setup = 'setup-0011223344556677'
            foreach ($directory in @($profile, (Join-Path $work 'tools/native-test-heroes'), (Join-Path $assets "native-scenes/$setup"),
                (Join-Path $work 'godot-client/Devilution.Client/Acceptance'), (Join-Path $work '.local/godot/native'))) {
                [void][IO.Directory]::CreateDirectory($directory)
            }
            try {
                foreach ($name in @('test-godot-native-depth-progression.ps1', 'NativeSpritePacks.ps1', 'NativeMonsterPack.ps1', 'native-test-heroes/warrior-l4.json')) {
                    Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $work "tools/$name")
                }
                foreach ($name in @('check-temp-leaks.ps1', 'TempHygiene.ps1')) {
                    Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $work "tools/$name")
                }
                $client = Join-Path $source '../godot-client'
                Copy-Item -LiteralPath (Join-Path $client 'LocalClient.ProfileHelpers.ps1') -Destination (Join-Path $work 'godot-client')
                foreach ($name in @('NativeDepthJourneySection.cs', 'NativeDepthResumeEvidence.cs')) {
                    Copy-Item -LiteralPath (Join-Path $client "Devilution.Client/Acceptance/$name") -Destination (Join-Path $work 'godot-client/Devilution.Client/Acceptance')
                }
                $native = @{
                    formatVersion=6; adapterId='devilution.diablo.cathedral-native-all-class-town.v1'
                    contentManifestHash='fixture'; classes=@(@{classId=0})
                    classProfile=@{formatVersion=4; adapterId='devilution.diablo.cathedral-native-class-progression.v1';
                        populationPolicy='original-diablo-single-player-normal-all-classes-town-l1-l4';
                        nativeDepth=4; nativePopulation=$true; nativePopulationClaim=$false; depthSeeds=@(2588,2588,1,4294967295);
                        levels=@(1..4); routes=@(1..8); doorMappings=@(1..4)}
                }
                [IO.File]::WriteAllText((Join-Path $profile 'cathedral-native-all-class-town-playtest.json'), ($native | ConvertTo-Json -Depth 5))
                $catalog = @{contentManifestHash='fixture'; scenePack="res://assets/native-scenes/$setup/native-scene-catalog.json"}
                [IO.File]::WriteAllText((Join-Path $assets "native-scenes/$setup/native-scene-catalog.json"), '{}')
                foreach ($kind in @('ui','item','monster','missile')) {
                    $envName = "GODEVILUTION_NATIVE_$($kind.ToUpperInvariant())_PACK"
                    [Environment]::SetEnvironmentVariable($envName, $null)
                    $catalog[$kind + 'Pack'] = "res://assets/$kind.json"
                    [IO.File]::WriteAllText((Join-Path $assets "$kind.json"), '{"automaps":[1,2,3,4,5],"hudLabels":{}}')
                }
                [IO.File]::WriteAllText((Join-Path $work '.local/godot/native/current.json'), ($catalog | ConvertTo-Json))
                $stub = @'
            param($PersistenceMode, [switch]$Headless, [switch]$Automated, $SessionDirectory, $QuitAfterSeconds,
                $ServerBuildConfiguration, $TickRateHz, $TestParticipantPath, $CathedralNativeTownProfileDirectory, $AcceptancePhase)
            if ($AcceptancePhase -cne 'TownSmoke' -or -not $Headless -or -not $Automated -or $TickRateHz -ne 200 -or
                $QuitAfterSeconds -ne 120 -or $PersistenceMode -ne 'cohort' -or
                [IO.Path]::GetFileName($TestParticipantPath) -cne 'warrior-l4.json' -or
                -not (Test-Path -LiteralPath $TestParticipantPath) -or $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_UI -ne '1') {
                throw 'Town Smoke did not launch its bounded headless Warrior acceptance phase.'
            }
            [void][IO.Directory]::CreateDirectory($SessionDirectory)
            [IO.File]::WriteAllText((Join-Path $SessionDirectory 'townsmoke.json'),
                '{"Passed":true,"LevelId":0,"ClassId":0,"TickRateHz":200,"NativePanels":{"SmithItemSeed":5,"GoldAfterBuy":300,"GoldAfterSell":400}}')
            [IO.File]::WriteAllText((Join-Path $SessionDirectory 'townsmoke-native-hud.json'),
                '{"CharacterOpened":true,"CharacterClosed":true,"MapOpened":true,"MapClosed":true,"MapDraws":1}')
            [IO.File]::AppendAllText((Join-Path $CathedralNativeTownProfileDirectory 'launches.txt'), ('TownSmoke' + [Environment]::NewLine))
            $global:LASTEXITCODE = 0
            '@
                [IO.File]::WriteAllText((Join-Path $work 'godot-client/run-local-client.ps1'), $stub)
                $journey = Join-Path $work 'tools/test-godot-native-depth-progression.ps1'
                $output = & $journey -ProfileDirectory $profile -TownSmoke
                if (($output -join ' ') -notmatch 'Native Town Smoke passed:' -or
                    @(Get-Content (Join-Path $profile 'launches.txt')).Count -ne 1) {
                    throw 'Town Smoke did not finish after its Town evidence.'
                }
                foreach ($invalid in @(@{TickRateHz=20}, @{Visible=$true}, @{RequireShrine=$true})) {
                    $failed = $false
                    try { & $journey -ProfileDirectory $profile -TownSmoke @invalid | Out-Null }
                    catch { if ($_.Exception.Message -notmatch '^-TownSmoke ') { throw }; $failed = $true }
                    if (-not $failed) { throw 'Town Smoke accepted incompatible launch parameters.' }
                }
                'PASS'
            } finally {
                $resolved = [IO.Path]::GetFullPath($work)
                $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
                if ([IO.Path]::GetDirectoryName($resolved) -eq $parent -and
                    [IO.Path]::GetFileName($resolved) -cmatch '^Godevilution-TownSmokeTest-[0-9a-f]{32}$') {
                    Remove-Item -LiteralPath $resolved -Recurse -Force
                }
            }
            """, "tools/test-godot-native-depth-progression.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }
}
