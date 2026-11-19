using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void RawSpritePackResolutionUsesMatchingSetupAndRejectsUnsafeOrMissingCatalogs()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Resolve-NativeSpritePack"], """
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-SpritePack-' + [guid]::NewGuid().ToString('N'))
            $previous = $env:GODEVILUTION_NATIVE_ITEM_PACK
            function Reject([scriptblock]$action) {
                $rejected = $false; try { & $action | Out-Null } catch { $rejected = $true }
                if (-not $rejected) { throw 'Invalid raw sprite pack accepted.' }
            }
            try {
                $catalog = Join-Path $work 'godot-client/Devilution.Client/assets/native-items/test/catalog.json'
                New-Item -ItemType Directory -Path (Split-Path $catalog -Parent) -Force | Out-Null
                [IO.File]::WriteAllText($catalog, '{}')
                $statePath = Join-Path $work '.local/godot/native/current.json'
                New-Item -ItemType Directory -Path (Split-Path $statePath -Parent) -Force | Out-Null
                $hash = 'a' * 64; $pack = 'res://assets/native-items/test/catalog.json'
                $env:GODEVILUTION_NATIVE_ITEM_PACK = $null
                Reject { Resolve-NativeSpritePack $work $hash 'Item' }
                @{ contentManifestHash = $hash; itemPack = $pack } | ConvertTo-Json | Set-Content -LiteralPath $statePath
                if ((Resolve-NativeSpritePack $work $hash 'Item') -cne $pack) { throw 'Item setup pack was not resolved.' }
                Reject { Resolve-NativeSpritePack $work ('b' * 64) 'Item' }
                foreach ($bad in @('res://assets/../outside.json', 'res://assets/native-items//catalog.json',
                        'res://assets/native-items/missing.json', 'user://outside.json', 'res://assets/native-items\catalog.json')) {
                    $env:GODEVILUTION_NATIVE_ITEM_PACK = $bad
                    Reject { Resolve-NativeSpritePack $work $hash 'Item' }
                }
                $env:GODEVILUTION_NATIVE_ITEM_PACK = $pack
                if ((Resolve-NativeSpritePack $work ('b' * 64) 'Item') -cne $pack) { throw 'Explicit custom pack was ignored.' }
                Write-Output 'PASS'
            } finally {
                $env:GODEVILUTION_NATIVE_ITEM_PACK = $previous
                $full = [IO.Path]::GetFullPath($work)
                if ((Split-Path $full -Parent) -eq [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92) -and
                    (Split-Path $full -Leaf) -match '^Godevilution-SpritePack-[a-f0-9]{32}$') {
                    Remove-Item -LiteralPath $full -Recurse -Force
                }
            }
            """, "tools/NativeSpritePacks.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }
    [Fact]
    public void NativeWorldEvidenceRejectsAnyPlaceholderHelperOrMissingRecorder()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Assert-NativeWorldArtEvidence"], """
            Assert-NativeWorldArtEvidence @{ NativeDraws = 100; PlaceholderDraws = 0; HelperOverlayDraws = 0 }
            foreach ($bad in @($null,
                    @{ NativeDraws = 0; PlaceholderDraws = 0; HelperOverlayDraws = 0 },
                    @{ NativeDraws = 100; PlaceholderDraws = 1; HelperOverlayDraws = 0 },
                    @{ NativeDraws = 100; PlaceholderDraws = 0; HelperOverlayDraws = 1 })) {
                $rejected = $false
                try { Assert-NativeWorldArtEvidence $bad } catch { $rejected = $true }
                if (-not $rejected) { throw 'Non-native or missing world evidence passed.' }
            }
            Write-Output 'PASS'
            """, "tools/NativeSpritePacks.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact]
    public void DepthLauncherResolvesNativeUiWithHudMetadataAndRejectsMissingDrawEvidence()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Resolve-NativeSpritePack", "Assert-NativeHudEvidence"], """
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-HudPack-' + [guid]::NewGuid().ToString('N'))
            $previous = $env:GODEVILUTION_NATIVE_UI_PACK
            function Reject([scriptblock]$action) {
                $rejected = $false; try { & $action | Out-Null } catch { $rejected = $true }
                if (-not $rejected) { throw 'Incomplete native UI was accepted.' }
            }
            try {
                $pack = 'res://assets/native-ui/test/catalog.json'
                $catalog = Join-Path $work 'godot-client/Devilution.Client/assets/native-ui/test/catalog.json'
                $state = Join-Path $work '.local/godot/native/current.json'
                New-Item -ItemType Directory -Path (Split-Path $catalog -Parent), (Split-Path $state -Parent) -Force | Out-Null
                @{ contentManifestHash = ('a' * 64); uiPack = $pack } | ConvertTo-Json | Set-Content -LiteralPath $state
                $env:GODEVILUTION_NATIVE_UI_PACK = $null
                [IO.File]::WriteAllText($catalog, '{}')
                Reject { Resolve-NativeSpritePack $work ('b' * 64) 'Ui' }
                [IO.File]::WriteAllText($catalog, '{"automaps":[0,1,2,3,4]}')
                Reject { Resolve-NativeSpritePack $work ('b' * 64) 'Ui' }
                [IO.File]::WriteAllText($catalog, '{"automaps":[0,1,2,3,4],"hudLabels":{}}')
                if ((Resolve-NativeSpritePack $work ('b' * 64) 'Ui') -cne $pack) { throw 'Native UI pack was not resolved.' }

                Reject { Assert-NativeHudEvidence $null }
                $evidence = @{ CharacterOpened = $true; CharacterClosed = $true; MapOpened = $true; MapClosed = $true; MapDraws = 0 }
                Reject { Assert-NativeHudEvidence $evidence }
                $evidence.MapDraws = 7
                Assert-NativeHudEvidence $evidence
                Write-Output 'PASS'
            } finally {
                $env:GODEVILUTION_NATIVE_UI_PACK = $previous
                $full = [IO.Path]::GetFullPath($work)
                if ((Split-Path $full -Parent) -eq [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92) -and
                    (Split-Path $full -Leaf) -match '^Godevilution-HudPack-[a-f0-9]{32}$') {
                    Remove-Item -LiteralPath $full -Recurse -Force
                }
            }
            """, "tools/NativeSpritePacks.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact]
    public void SpriteEvidenceRejectsFallbackRowsWithoutRequiringLootOnFloorsWithNoLoot()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Assert-NativeSpriteEvidence"], """
            Assert-NativeSpriteEvidence @() 'missile' @() # No visible missile means no draw requirement.
            foreach ($rows in @(@(), @(@{ LevelId = 4; Entities = 1; NativeDraws = 1; Fallbacks = 0 }))) {
                $rejectedMissingMissile = $false
                try { Assert-NativeSpriteEvidence $rows 'missile' @(5) } catch { $rejectedMissingMissile = $true }
                if (-not $rejectedMissingMissile) { throw 'An observed L5 missile without L5 native draws was accepted.' }
            }
            Assert-NativeSpriteEvidence @(@{ LevelId = 5; Entities = 1; NativeDraws = 1; Fallbacks = 0 }) 'missile' @(5)
            $rejectedEmpty = $false
            try { Assert-NativeSpriteEvidence @() 'item' } catch { $rejectedEmpty = $true }
            if (-not $rejectedEmpty) { throw 'No item draws were accepted.' }
            Assert-NativeSpriteEvidence @(@{ LevelId = 1; Entities = 1; NativeDraws = 1; Fallbacks = 0 }) 'item'
            $rejectedEmptyObject = $false
            try { Assert-NativeSpriteEvidence @() 'object' } catch { $rejectedEmptyObject = $true }
            if (-not $rejectedEmptyObject) { throw 'Empty object evidence was accepted.' }
            foreach ($level in @(1, 7, 8)) {
                Assert-NativeSpriteEvidence @(@{ LevelId = $level; Entities = 1; NativeDraws = 1; Fallbacks = 0 }) 'object'
                $rejectedObjectFallback = $false
                try { Assert-NativeSpriteEvidence @(@{ LevelId = $level; Entities = 1; NativeDraws = 0; Fallbacks = 1 }) 'object' } catch { $rejectedObjectFallback = $true }
                if (-not $rejectedObjectFallback) { throw "Generic object fallback on L$level was accepted." }
            }
            $rejected = $false
            try { Assert-NativeSpriteEvidence @(@{ LevelId = 1; Entities = 1; NativeDraws = 0; Fallbacks = 1 }) 'item' } catch { $rejected = $true }
            if (-not $rejected) { throw 'A fallback marker was accepted.' }
            Write-Output 'PASS'
            """, "tools/NativeSpritePacks.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }
}
