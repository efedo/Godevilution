using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void MonsterPackResolutionRequiresARealSafeFifthPackAndMatchingSetupProfile()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Resolve-NativeMonsterPack"], """
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-MonsterPack-' + [guid]::NewGuid().ToString('N'))
            $previous = $env:GODEVILUTION_NATIVE_MONSTER_PACK
            function Reject([scriptblock]$action) {
                $rejected = $false; try { & $action | Out-Null } catch { $rejected = $true }
                if (-not $rejected) { throw 'Unsafe/missing/mismatched monster pack was accepted.' }
            }
            try {
                $catalog = Join-Path $work 'godot-client/Devilution.Client/assets/native-monsters/test/catalog.json'
                New-Item -ItemType Directory -Path (Split-Path $catalog -Parent) -Force | Out-Null
                [IO.File]::WriteAllText($catalog, '{}')
                $statePath = Join-Path $work '.local/godot/native/current.json'
                New-Item -ItemType Directory -Path (Split-Path $statePath -Parent) -Force | Out-Null
                $hash = 'a' * 64; $pack = 'res://assets/native-monsters/test/catalog.json'
                $env:GODEVILUTION_NATIVE_MONSTER_PACK = $null
                Reject { Resolve-NativeMonsterPack $work $hash }
                @{ contentManifestHash = $hash; monsterPack = $pack } | ConvertTo-Json | Set-Content -LiteralPath $statePath
                if ((Resolve-NativeMonsterPack $work $hash) -cne $pack) { throw 'The fifth setup pack was not resolved.' }
                Reject { Resolve-NativeMonsterPack $work ('b' * 64) }
                foreach ($bad in @('res://assets/../outside.json', 'res://assets/native-monsters//catalog.json',
                        'res://assets/native-monsters/missing.json', 'user://outside.json', 'res://assets/native-monsters\catalog.json')) {
                    $env:GODEVILUTION_NATIVE_MONSTER_PACK = $bad
                    Reject { Resolve-NativeMonsterPack $work $hash }
                }
                $env:GODEVILUTION_NATIVE_MONSTER_PACK = $pack
                if ((Resolve-NativeMonsterPack $work ('b' * 64)) -cne $pack) { throw 'Explicit custom-profile pack was ignored.' }
                Write-Output 'PASS'
            } finally {
                $env:GODEVILUTION_NATIVE_MONSTER_PACK = $previous
                $full = [IO.Path]::GetFullPath($work)
                if ((Split-Path $full -Parent) -eq [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92) -and
                    (Split-Path $full -Leaf) -match '^Godevilution-MonsterPack-[a-f0-9]{32}$') {
                    Remove-Item -LiteralPath $full -Recurse -Force
                }
            }
            """, "tools/NativeMonsterPack.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact]
    public void MonsterJourneyEvidenceRequiresNativeDrawsOnEveryFoughtFloorAndRejectsAnyFallback()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Assert-NativeDepthMonsterEvidence"], """
            function Reject([scriptblock]$action) {
                $rejected = $false; try { & $action | Out-Null } catch { $rejected = $true }
                if (-not $rejected) { throw 'Missing native monster evidence was accepted.' }
            }
            $rows = @(foreach ($level in 1..8) { @{ LevelId = $level; Entities = 1; NativeDraws = 2; Fallbacks = 0; NativeTypes = @(0); Kills = 1; NativeCorpseDraws = 1 } })
            $journey = @{ NativeMonsterArt = $rows }
            Assert-NativeDepthMonsterEvidence $journey 1 8
            Assert-NativeDepthMonsterEvidence @{ NativeMonsterArt = @($rows[3]) } 4 4
            Reject { Assert-NativeDepthMonsterEvidence @{ NativeMonsterArt = @($rows[0]) } 1 8 }
            Reject { Assert-NativeDepthMonsterEvidence @{ NativeMonsterArt = @($rows[0], $rows[0]) } 1 1 }
            $rows[3].NativeCorpseDraws = 0
            Reject { Assert-NativeDepthMonsterEvidence $journey 1 8 }
            $rows[3].NativeCorpseDraws = 1
            $rows[3].Fallbacks = 1
            Reject { Assert-NativeDepthMonsterEvidence $journey 1 8 }
            $rows[3].Fallbacks = 0; $rows[3].NativeTypes = @()
            Reject { Assert-NativeDepthMonsterEvidence $journey 1 8 }
            foreach ($type in 56..59) {
                $exempted = @{ NativeMonsterArt = @(@{ LevelId = 4; Entities = 1; NativeDraws = 0; Fallbacks = 0; NativeTypes = @(); ExemptedTypes = @($type); Kills = 0; NativeCorpseDraws = 0 }) }
                Assert-NativeDepthMonsterEvidence $exempted 4 4
                $exempted.NativeMonsterArt[0].ExemptedTypes = @(55)
                Reject { Assert-NativeDepthMonsterEvidence $exempted 4 4 }
                $exempted.NativeMonsterArt[0].ExemptedTypes = @(60)
                Reject { Assert-NativeDepthMonsterEvidence $exempted 4 4 }
            }
            Write-Output 'PASS'
            """, "tools/NativeMonsterPack.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }
    [Fact]
    public void MonsterImportMarkerIsPresentForExistingSetupPacksWithoutHidingOtherNativePacks()
    {
        var assets = Path.Combine(FindRepositoryRoot(), "godot-client", "Devilution.Client", "assets");
        Assert.Empty(File.ReadAllBytes(Path.Combine(assets, "native-monsters", ".gdignore")));
        foreach (var folder in new[] { "native-players", "native-scenes", "native-towners", "native-objects" })
            Assert.False(File.Exists(Path.Combine(assets, folder, ".gdignore")));
    }

}
