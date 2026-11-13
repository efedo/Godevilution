# Resolve the fifth native setup pack without starting Godot or changing a session/profile.
function Resolve-NativeMonsterPack([string]$RepositoryRoot, [string]$ContentHash) {
    $pack = $env:GODEVILUTION_NATIVE_MONSTER_PACK
    if ([string]::IsNullOrWhiteSpace($pack)) {
        $statePath = Join-Path $RepositoryRoot '.local/godot/native/current.json'
        if (-not (Test-Path -LiteralPath $statePath -PathType Leaf)) { throw 'Native monster art requires run-godot-client.ps1 -SetupOnly or GODEVILUTION_NATIVE_MONSTER_PACK.' }
        $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        if ($state.contentManifestHash -cne $ContentHash) { throw 'Native monster setup does not match the journey profile; configure its native monster pack explicitly.' }
        $pack = [string]$state.monsterPack
    }
    if ([string]::IsNullOrWhiteSpace($pack) -or -not $pack.StartsWith('res://assets/', [StringComparison]::Ordinal)) {
        throw 'A native monster catalog is required; rebuild the native setup with run-godot-client.ps1 -SetupOnly.'
    }
    $unsafe = @($pack.Substring(6).Split('/') | Where-Object {
        $_ -eq '' -or $_ -in @('.', '..') -or $_.Contains([char]92) -or $_.Contains(':') -or $_ -match '[\x00-\x1f]'
    })
    if ($unsafe.Count -ne 0) { throw 'Native monster catalog path is unsafe.' }
    $catalog = Join-Path (Join-Path $RepositoryRoot 'godot-client/Devilution.Client') $pack.Substring(6)
    if (-not (Test-Path -LiteralPath $catalog -PathType Leaf)) { throw "Native monster catalog is missing: $catalog" }
    return $pack
}

function Assert-NativeDepthMonsterEvidence($Journey, [int]$FirstFight, [int]$TargetDepth) {
    if ($FirstFight -lt 1 -or $TargetDepth -gt 8 -or $FirstFight -gt $TargetDepth) { throw 'Native monster evidence has an invalid floor range.' }
    foreach ($level in $FirstFight..$TargetDepth) {
        $evidence = @($Journey.NativeMonsterArt | Where-Object { $_.LevelId -eq $level })
        if ($evidence.Count -ne 1 -or $evidence[0].Entities -lt 1 -or $evidence[0].Fallbacks -ne 0) {
            throw "L$level lacks complete native monster art evidence or used a square fallback."
        }
        $row = $evidence[0]
        $nativeTypes = @($row.NativeTypes | Where-Object { $null -ne $_ })
        $exemptedTypes = @($row.ExemptedTypes | Where-Object { $null -ne $_ })
        $invalidExemption = @($exemptedTypes | Where-Object { $_ -lt 56 -or $_ -gt 59 }).Count -ne 0
        $nativeProof = $row.NativeDraws -gt 0 -and $nativeTypes.Count -gt 0
        $exemptedOnly = $row.NativeDraws -eq 0 -and $nativeTypes.Count -eq 0 -and $exemptedTypes.Count -gt 0
        if ($invalidExemption -or (-not $nativeProof -and -not $exemptedOnly)) {
            throw "L$level lacks native monster draws or a known unspawned Worm exemption."
        }
        if ($row.Kills -gt 0 -and $row.NativeCorpseDraws -lt 1) {
            throw "L$level has kills but lacks native Death corpse draw evidence."
        }
    }
}
