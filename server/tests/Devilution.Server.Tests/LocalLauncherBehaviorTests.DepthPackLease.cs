using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void DepthJourneyKeepsItsPublishedGenerationLeasedWhileTheLauncherStages()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness([], """
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-DepthLease-' + [guid]::NewGuid().ToString('N'))
            $source = Split-Path (Split-Path $launcherPath -Parent) -Parent
            $generationId = 'setup-0123456789abcdef'
            $manifest = 'fixture-hash'
            try {
                foreach ($file in @(
                    'tools/test-godot-native-depth-progression.ps1', 'tools/NativeMonsterPack.ps1', 'tools/NativeSpritePacks.ps1',
                    'godot-client/LocalClient.ProfileHelpers.ps1',
                    'godot-client/Devilution.Client/Acceptance/NativeDepthJourneySection.cs',
                    'godot-client/Devilution.Client/Acceptance/NativeDepthResumeEvidence.cs')) {
                    $target = Join-Path $work $file
                    New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
                    Copy-Item -LiteralPath (Join-Path $source $file) -Destination $target
                }

                $marker = @{ contentManifestHash = $manifest }
                foreach ($kind in @('scene','monster','item','missile','ui')) {
                    $family = if ($kind -eq 'ui') { 'ui' } else { $kind + 's' }
                    $relative = "assets/native-$family/$generationId/native-$kind-catalog.json"
                    $catalog = Join-Path $work ('godot-client/Devilution.Client/' + $relative)
                    New-Item -ItemType Directory -Path (Split-Path $catalog -Parent) -Force | Out-Null
                    [IO.File]::WriteAllText($catalog, '{"automaps":[1,2,3,4,5],"hudLabels":{}}')
                    $marker[$kind + 'Pack'] = 'res://' + $relative
                    [Environment]::SetEnvironmentVariable("GODEVILUTION_NATIVE_$($kind.ToUpperInvariant())_PACK", $null)
                }
                $markerPath = Join-Path $work '.local/godot/native/current.json'
                New-Item -ItemType Directory -Path (Split-Path $markerPath -Parent) -Force | Out-Null
                $marker | ConvertTo-Json | Set-Content -LiteralPath $markerPath
                $profile = Join-Path $work 'profile'
                New-Item -ItemType Directory -Path $profile | Out-Null
                @{ formatVersion = 3; adapterId = 'devilution.diablo.cathedral-native-depth-progression.v1'
                   populationPolicy = 'original-diablo-single-player-normal-rogue-town-l1-l4'
                   nativeDepth = 4; nativePopulation = $true; nativePopulationClaim = $false
                   depthSeeds = @(2588,2588,1,4294967295); levels = @(1..4); routes = @(1..8); doorMappings = @(1..4)
                   contentManifestHash = $manifest } | ConvertTo-Json |
                    Set-Content -LiteralPath (Join-Path $profile 'cathedral-native-depth-progression-playtest.json')
                @'
            param($PersistenceMode, $Headless, $Automated, $SessionDirectory, $QuitAfterSeconds,
                $ServerBuildConfiguration, $TickRateHz, $CathedralNativeDepthProgressionProfileDirectory, $AcceptancePhase)
            $leasePath = Join-Path $PSScriptRoot 'Devilution.Client/assets/native-scenes/setup-0123456789abcdef/.lease'
            try { $retire = [IO.File]::Open($leasePath, 'OpenOrCreate', 'ReadWrite', 'None') }
            catch [IO.IOException] { $retire = $null }
            if ($null -ne $retire) { $retire.Dispose(); throw 'Depth journey left its selected pack generation reclaimable.' }
            foreach ($kind in @('MONSTER','ITEM','MISSILE','UI')) {
                $pack = [Environment]::GetEnvironmentVariable("GODEVILUTION_NATIVE_$($kind)_PACK")
                if ($pack -notlike 'res://*/setup-0123456789abcdef/*') { throw "Wrong generation selected for $kind." }
            }
            # Stand-in staging child. The real Godot launcher is never run.
            throw 'staging child observed the depth lease'
            '@ | Set-Content -LiteralPath (Join-Path $work 'godot-client/run-local-client.ps1')
                try {
                    & (Join-Path $work 'tools/test-godot-native-depth-progression.ps1') -ProfileDirectory $profile
                    throw 'Staging child did not run.'
                } catch {
                    if ($_.Exception.Message -ne 'staging child observed the depth lease') { throw }
                }
                $released = [IO.File]::Open((Join-Path $work 'godot-client/Devilution.Client/assets/native-scenes/setup-0123456789abcdef/.lease'),
                    'Open', 'ReadWrite', 'None')
                $released.Dispose()
            } finally {
                Remove-Item -LiteralPath $work -Recurse -Force
            }
            'PASS'
            """, "tools/test-godot-native-depth-progression.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }
}
