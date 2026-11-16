# Raw sprite catalogs use .gdignore; FileAccess reads the bytes from the staged project.
function Resolve-NativeSpritePack([string]$RepositoryRoot, [string]$ContentHash, [ValidateSet('Item','Missile')][string]$Kind) {
    $variable = 'GODEVILUTION_NATIVE_' + $Kind.ToUpperInvariant() + '_PACK'
    $pack = [Environment]::GetEnvironmentVariable($variable)
    if ([string]::IsNullOrWhiteSpace($pack)) {
        $statePath = Join-Path $RepositoryRoot '.local/godot/native/current.json'
        if (-not (Test-Path -LiteralPath $statePath -PathType Leaf)) { throw "Native $Kind art requires native setup or $variable." }
        $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        if ($state.contentManifestHash -cne $ContentHash) { throw "Native $Kind setup does not match the journey profile." }
        $pack = [string]$state.($Kind.ToLowerInvariant() + 'Pack')
    }
    if ([string]::IsNullOrWhiteSpace($pack) -or -not $pack.StartsWith('res://assets/', [StringComparison]::Ordinal)) {
        throw "Rebuild native setup: a native $Kind catalog is required."
    }
    foreach ($part in $pack.Substring(6).Split('/')) {
        if ($part -eq '' -or $part -in @('.', '..') -or $part.Contains([char]92) -or $part.Contains(':') -or $part -match '[\x00-\x1f]') { throw "Unsafe native $Kind catalog path." }
    }
    if (-not (Test-Path -LiteralPath (Join-Path (Join-Path $RepositoryRoot 'godot-client/Devilution.Client') $pack.Substring(6)) -PathType Leaf)) {
        throw "Native $Kind catalog is missing: $pack"
    }
    return $pack
}
function Assert-NativeSpriteEvidence($Rows, [string]$Kind, [uint32[]]$RequiredLevels = @()) {
    foreach ($level in $RequiredLevels) {
        if (@($Rows | Where-Object { $_.LevelId -eq $level -and $_.NativeDraws -gt 0 }).Count -eq 0) {
            throw "The journey observed a $Kind on L$level without any native draws."
        }
    }
    if ($Kind -in @('item', 'object') -and @($Rows).Count -eq 0) { throw "The journey observed no native $Kind draws." }
    foreach ($row in @($Rows)) {
        if ($null -eq $row -or $row.Fallbacks -ne 0 -or $row.Entities -lt 1 -or $row.NativeDraws -lt 1) {
            throw "Native $Kind draw evidence contains a fallback or an invalid count."
        }
    }
}

function Assert-NativeWorldArtEvidence($Evidence) {
    if ($null -eq $Evidence -or $Evidence.NativeDraws -lt 1 -or $Evidence.PlaceholderDraws -ne 0 -or $Evidence.HelperOverlayDraws -ne 0) {
        throw 'Native world draw evidence is missing or contains a placeholder/helper overlay.'
    }
}
