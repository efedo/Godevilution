# Raw sprite catalogs use .gdignore; FileAccess reads the bytes from the staged project.
function Resolve-NativeSpritePack([string]$RepositoryRoot, [string]$ContentHash, [ValidateSet('Item','Missile','Ui')][string]$Kind, $SetupState) {
    $variable = 'GODEVILUTION_NATIVE_' + $Kind.ToUpperInvariant() + '_PACK'
    $pack = [Environment]::GetEnvironmentVariable($variable)
    if ([string]::IsNullOrWhiteSpace($pack)) {
        if ($null -eq $SetupState) {
            $statePath = Join-Path $RepositoryRoot '.local/godot/native/current.json'
            if (-not (Test-Path -LiteralPath $statePath -PathType Leaf)) { throw "Native $Kind art requires native setup or $variable." }
            $SetupState = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        }
        if ($Kind -ne 'Ui' -and $SetupState.contentManifestHash -cne $ContentHash) { throw "Native $Kind setup does not match the journey profile." }
        $pack = [string]$SetupState.($Kind.ToLowerInvariant() + 'Pack')
    }
    if ([string]::IsNullOrWhiteSpace($pack) -or -not $pack.StartsWith('res://assets/', [StringComparison]::Ordinal)) {
        throw "Rebuild native setup: a native $Kind catalog is required."
    }
    foreach ($part in $pack.Substring(6).Split('/')) {
        if ($part -eq '' -or $part -in @('.', '..') -or $part.Contains([char]92) -or $part.Contains(':') -or $part -match '[\x00-\x1f]') { throw "Unsafe native $Kind catalog path." }
    }
    $catalogPath = Join-Path (Join-Path $RepositoryRoot 'godot-client/Devilution.Client') $pack.Substring(6)
    if (-not (Test-Path -LiteralPath $catalogPath -PathType Leaf)) {
        throw "Native $Kind catalog is missing: $pack"
    }
    if ($Kind -eq 'Ui') {
        $catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
        if ($null -eq $catalog -or $null -eq $catalog.PSObject.Properties['automaps'] -or @($catalog.automaps).Count -ne 5 -or
            $null -eq $catalog.PSObject.Properties['hudLabels'] -or $null -eq $catalog.hudLabels) {
            throw 'Rebuild native setup: the journey requires native AMP and HUD metadata.'
        }
    }
    return $pack
}

function Assert-NativeHudEvidence($Evidence) {
    if ($null -eq $Evidence -or $Evidence.CharacterOpened -ne $true -or $Evidence.CharacterClosed -ne $true -or
        $Evidence.MapOpened -ne $true -or $Evidence.MapClosed -ne $true -or $Evidence.MapDraws -lt 1) {
        throw 'The depth journey did not exercise the native HUD and render automap tiles.'
    }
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
