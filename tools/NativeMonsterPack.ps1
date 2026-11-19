# Resolve the fifth native setup pack without starting Godot or changing a session/profile.
function Resolve-NativeMonsterPack([string]$RepositoryRoot, [string]$ContentHash, $SetupState) {
    $pack = $env:GODEVILUTION_NATIVE_MONSTER_PACK
    if ([string]::IsNullOrWhiteSpace($pack)) {
        if ($null -eq $SetupState) {
            $statePath = Join-Path $RepositoryRoot '.local/godot/native/current.json'
            if (-not (Test-Path -LiteralPath $statePath -PathType Leaf)) { throw 'Native monster art requires run-godot-client.ps1 -SetupOnly or GODEVILUTION_NATIVE_MONSTER_PACK.' }
            $SetupState = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        }
        if ($SetupState.contentManifestHash -cne $ContentHash) { throw 'Native monster setup does not match the journey profile; configure its native monster pack explicitly.' }
        $pack = [string]$SetupState.monsterPack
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
    if ($FirstFight -lt 1 -or $TargetDepth -gt 16 -or $FirstFight -gt $TargetDepth) { throw 'Native monster evidence has an invalid floor range.' }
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

# Visible runs alone require a real PNG pair for every fought floor. Filenames are confined to the session directory.
function Assert-NativeDepthFightCaptures($Journey, [int]$FirstFight, [int]$TargetDepth, [string]$SessionDirectory) {
    if ($FirstFight -lt 1 -or $TargetDepth -gt 16 -or $FirstFight -gt $TargetDepth) { throw 'Native fight captures have an invalid floor range.' }
    $rows = @($Journey.NativeFightCaptures)
    if ($rows.Count -ne ($TargetDepth - $FirstFight + 1)) { throw 'The visible journey lacks a native fight/corpse capture pair on every fought floor.' }
    foreach ($level in $FirstFight..$TargetDepth) {
        $matches = @($rows | Where-Object { $_.LevelId -eq $level })
        if ($matches.Count -ne 1) { throw "L$level lacks a unique native fight/corpse capture pair." }
        $row = $matches[0]
        if ($row.EntityId -le 0 -or $null -eq $row.NativeMonsterType -or $row.NativeMonsterType -lt 0 -or $row.NativeMonsterType -gt 137 -or
            $null -eq $row.Fight -or $null -eq $row.Corpse -or
            $row.Fight.Graphic -cnotin @('Stand','Walk','Attack','GotHit','Special') -or $row.Corpse.Graphic -cne 'Death' -or
            $null -eq $row.Fight.SnapshotTick -or $null -eq $row.Corpse.SnapshotTick -or $row.Corpse.SnapshotTick -lt $row.Fight.SnapshotTick) {
            throw "L$level has invalid native fight/corpse capture provenance."
        }
        $ordinal = 2 * ($level - $FirstFight) + 1
        foreach ($entry in @(@($row.Fight, $ordinal), @($row.Corpse, ($ordinal + 1)))) {
            $frame = $entry[0]
            $expected = 'native-fight-{0:D2}-L{1}.png' -f [int]$entry[1], $level
            if ($frame.File -cne $expected -or $null -eq $frame.Frame -or $frame.Frame -lt 0 -or $frame.Frame -gt 63 -or
                $null -eq $frame.Direction -or $frame.Direction -lt 0 -or $frame.Direction -gt 7 -or
                -not (Test-Path -LiteralPath (Join-Path $SessionDirectory $expected) -PathType Leaf)) {
                throw "L$level lacks its saved native fight frame '$expected'."
            }
        }
    }
}
