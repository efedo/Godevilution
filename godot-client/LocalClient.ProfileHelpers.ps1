function Assert-WritableDirectory([string]$Path, [string]$Purpose) {
    New-Item -ItemType Directory -Path $Path -Force | Out-Null
    $probePath = Join-Path $Path ('.godevilution-write-probe-' + [guid]::NewGuid().ToString('N'))
    try {
        [IO.File]::WriteAllText($probePath, $Purpose)
    } catch {
        throw "Godot $Purpose storage is not writable: $Path. $($_.Exception.Message)"
    } finally {
        if (Test-Path -LiteralPath $probePath) {
            Remove-Item -LiteralPath $probePath -Force -ErrorAction SilentlyContinue
        }
    }
}

function Assert-NoCathedralReparsePoint([string]$Path) {
    $candidate = [IO.Path]::GetFullPath($Path)
    while ($candidate) {
        if ((Test-Path -LiteralPath $candidate) -and
            ((Get-Item -LiteralPath $candidate -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Cathedral profile and session paths must not traverse reparse points.'
        }
        $parent = [IO.Directory]::GetParent($candidate)
        $candidate = if ($null -eq $parent) { $null } else { $parent.FullName }
    }
}

function Get-CathedralContentTreeHash([string]$ContentRoot) {
    $files = [string[]]@(Get-ChildItem -LiteralPath $ContentRoot -Force -Recurse -File -ErrorAction Stop | ForEach-Object {
        $_.FullName.Substring($ContentRoot.Length).TrimStart('\', '/').Replace('\', '/')
    })
    if ($files.Count -eq 0) { throw 'The compiled Cathedral content directory is empty.' }
    [Array]::Sort($files, [StringComparer]::Ordinal)
    $hashInput = [Text.StringBuilder]::new()
    foreach ($relative in $files) {
        $file = Join-Path $ContentRoot $relative
        [void]$hashInput.Append($relative.Length).Append(':').Append($relative).Append(':')
        [void]$hashInput.Append((Get-FileSha256 $file).ToUpperInvariant()).Append("`n")
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($hashInput.ToString()))).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Get-CathedralPlaytestProfile([string]$Directory, [string]$Session, [bool]$Depths = $false) {
    $root = [IO.Path]::GetFullPath($Directory).TrimEnd('\', '/')
    $sessionRoot = [IO.Path]::GetFullPath($Session)
    if ($root.Contains('"') -or $sessionRoot.Contains('"')) { throw 'Cathedral paths must not contain quotes.' }
    Assert-NoCathedralReparsePoint $root
    Assert-NoCathedralReparsePoint $sessionRoot
    $allowedSessions = Join-Path $root 'sessions'
    if (-not $sessionRoot.StartsWith($allowedSessions.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Cathedral saves must be in a separate child directory under the compiled profile sessions directory.'
    }
    $metadataPath = Join-Path $root $(if ($Depths) { 'cathedral-depths-playtest.json' } else { 'cathedral-playtest.json' })
    Assert-NoCathedralReparsePoint $metadataPath
    $metadata = Get-Content -LiteralPath $metadataPath -Raw -ErrorAction Stop | ConvertFrom-Json
    $expectedAdapter = if ($Depths) { 'devilution.diablo.cathedral-depths.v1' } else { 'devilution.diablo.cathedral-l1.v1' }
    $expectedContent = if ($Depths) { 'godevilution.cathedral-depths-playtest' } else { 'godevilution.cathedral-playtest' }
    if ($metadata.FormatVersion -ne 1 -or $metadata.AdapterId -cne $expectedAdapter -or
        $metadata.ContentDirectory -cne 'content' -or $metadata.ContentId -cne $expectedContent -or
        $metadata.ContentVersion -cne '0.1.0' -or (-not $Depths -and $metadata.Entry -cne 'main') -or
        $metadata.ContentManifestHash -notmatch '^[0-9a-fA-F]{64}$' -or $metadata.PackFileHash -notmatch '^[0-9A-F]{64}$') {
        throw 'Unsupported or incomplete Cathedral playtest profile.'
    }
    if ($Depths) {
        if (@($metadata.Levels).Count -ne 4 -or @($metadata.DepthSeeds).Count -ne 4 -or
            $metadata.Entry -cne 'main' -or $metadata.NativePopulationClaim -isnot [bool] -or $metadata.NativePopulationClaim -or
            $metadata.PlacementPolicy -cnotin @('none', 'authored-diagnostic')) {
            throw 'Cathedral depth profiles require four explicit seeds and no native population claim.'
        }
        for ($index = 0; $index -lt 4; $index++) {
            $level = $metadata.Levels[$index]
            $seed = $metadata.DepthSeeds[$index]
            # JSON integers deserialize as Int32/Int64; coercion would accept null, strings or booleans.
            if (($seed -isnot [int] -and $seed -isnot [long]) -or $seed -lt 0 -or $seed -gt [uint32]::MaxValue -or
                ($level.DungeonSeed -isnot [int] -and $level.DungeonSeed -isnot [long]) -or
                $level.DungeonSeed -lt 0 -or $level.DungeonSeed -gt [uint32]::MaxValue) {
                throw 'Cathedral depth seeds must be unsigned 32-bit integer JSON numbers.'
            }
            if ($level.Depth -ne ($index + 1) -or $level.LevelId -ne ($index + 1) -or $level.Entry -cne 'main' -or
                $level.DungeonSeed -ne $seed) {
                throw 'Cathedral depth profiles require ordered depths 1-4 and MAIN entries.'
            }
        }
    }
    $contentRoot = Join-Path $root 'content'
    Assert-NoCathedralReparsePoint $contentRoot
    if (Test-Path -LiteralPath $sessionRoot) {
        foreach ($entry in Get-ChildItem -LiteralPath $sessionRoot -Force -Recurse -ErrorAction Stop) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cathedral session storage contains a reparse point.' }
        }
    }
    foreach ($entry in Get-ChildItem -LiteralPath $contentRoot -Force -Recurse -ErrorAction Stop) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Compiled Cathedral content contains a reparse point.' }
    }
    $treeHash = Get-CathedralContentTreeHash $contentRoot
    if ($treeHash -cne $metadata.PackFileHash) { throw 'The compiled Cathedral pack hash does not match its published profile.' }
    return [pscustomobject]@{
        Metadata = $metadata; MetadataPath = $metadataPath; ContentRoot = $contentRoot
        MetadataHash = (Get-FileSha256 $metadataPath).ToUpperInvariant()
        ContentTreeHash = $treeHash
    }
}

function Get-CathedralDoorPlaytestProfile([string]$Directory, [string]$Session) {
    # Door profiles deliberately use a separate metadata identity and session
    # marker so ordinary L1/depth saves can never adopt mutable-door content.
    $root = [IO.Path]::GetFullPath($Directory).TrimEnd('\', '/')
    $sessionRoot = [IO.Path]::GetFullPath($Session)
    if ($root.Contains('"') -or $sessionRoot.Contains('"')) { throw 'Cathedral door paths must not contain quotes.' }
    Assert-NoCathedralReparsePoint $root
    Assert-NoCathedralReparsePoint $sessionRoot
    $allowedSessions = Join-Path $root 'sessions'
    if (-not $sessionRoot.StartsWith($allowedSessions.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Cathedral door saves must be in a separate child directory under the compiled profile sessions directory.'
    }
    $metadataPath = Join-Path $root 'cathedral-doors-playtest.json'
    Assert-NoCathedralReparsePoint $metadataPath
    $metadata = Get-Content -LiteralPath $metadataPath -Raw -ErrorAction Stop | ConvertFrom-Json
    if (($metadata.FormatVersion -isnot [int] -and $metadata.FormatVersion -isnot [long]) -or $metadata.FormatVersion -ne 1 -or $metadata.AdapterId -cne 'devilution.diablo.cathedral-doors.v1' -or
        $metadata.ContentDirectory -cne 'content' -or $metadata.ContentId -cne 'godevilution.cathedral-doors-playtest' -or
        $metadata.ContentVersion -cne '0.1.0' -or $metadata.Entry -cne 'main' -or
        $metadata.ContentManifestHash -notmatch '^[0-9a-fA-F]{64}$' -or $metadata.PackFileHash -notmatch '^[0-9A-F]{64}$') {
        throw 'Unsupported or incomplete Cathedral door playtest profile.'
    }
    if (@($metadata.DepthSeeds).Count -ne 4 -or @($metadata.Levels).Count -ne 4 -or
        $metadata.PlacementPolicy -cnotin @('none', 'authored-diagnostic') -or
        $metadata.NativePopulationClaim -isnot [bool] -or $metadata.NativePopulationClaim -or
        $metadata.DoorProfileId -cne 'original-diablo.cathedral-doors' -or
        ($metadata.DoorProfileRevision -isnot [int] -and $metadata.DoorProfileRevision -isnot [long]) -or $metadata.DoorProfileRevision -ne 1 -or
        $metadata.DoorCatalogFingerprint -notmatch '^[0-9a-fA-F]{64}$' -or
        @($metadata.DoorMappings).Count -ne 4 -or @($metadata.Routes).Count -ne 8) {
        throw 'Cathedral door profiles require four ordered depths, the no-population policy, and a complete door catalog identity.'
    }
    for ($index = 0; $index -lt 4; $index++) {
        $seed = $metadata.DepthSeeds[$index]
        $level = $metadata.Levels[$index]
        $levelSymbol = @('cathedral', 'cathedral_depth_2', 'cathedral_depth_3', 'cathedral_depth_4')[$index]
        if (($seed -isnot [int] -and $seed -isnot [long]) -or $seed -lt 0 -or $seed -gt [uint32]::MaxValue -or
            ($level.Depth -isnot [int] -and $level.Depth -isnot [long]) -or ($level.LevelId -isnot [int] -and $level.LevelId -isnot [long]) -or
            $level.Depth -ne ($index + 1) -or $level.LevelId -ne ($index + 1) -or $level.LevelSymbol -cne $levelSymbol -or
            $level.Entry -cne 'main' -or ($level.DungeonSeed -isnot [int] -and $level.DungeonSeed -isnot [long]) -or
            $level.DungeonSeed -lt 0 -or $level.DungeonSeed -gt [uint32]::MaxValue -or
            $level.DungeonSeed -ne $seed) {
            throw 'Cathedral door profile depths and seeds must be ordered unsigned 32-bit integer JSON values.'
        }
        $mapping = $metadata.DoorMappings[$index]
        if (($mapping.Depth -isnot [int] -and $mapping.Depth -isnot [long]) -or ($mapping.LevelId -isnot [int] -and $mapping.LevelId -isnot [long]) -or
            ($mapping.LeftObjectId -isnot [int] -and $mapping.LeftObjectId -isnot [long]) -or ($mapping.RightObjectId -isnot [int] -and $mapping.RightObjectId -isnot [long]) -or
            ($mapping.LeftNativeObjectId -isnot [int] -and $mapping.LeftNativeObjectId -isnot [long]) -or ($mapping.RightNativeObjectId -isnot [int] -and $mapping.RightNativeObjectId -isnot [long]) -or
            $mapping.Depth -ne ($index + 1) -or $mapping.LevelId -ne ($index + 1) -or
            $mapping.LevelSymbol -cne $levelSymbol -or $mapping.LeftObjectId -ne 1 -or $mapping.RightObjectId -ne 2 -or
            $mapping.LeftNativeObjectId -ne 1 -or $mapping.RightNativeObjectId -ne 2 -or
            $mapping.LeftObjectSymbol -cne 'l1_left_door' -or $mapping.RightObjectSymbol -cne 'l1_right_door') {
            throw 'Cathedral door profile mappings must contain ordered depths and native left/right object IDs 1/2.'
        }
    }
    $catalogCanonical = [string]::Join("`n", @($metadata.DoorMappings | ForEach-Object {
        '{0}:{1}:{2}' -f $_.LevelId, $_.LeftObjectId, $_.RightObjectId
    }))
    $catalogSha = [Security.Cryptography.SHA256]::Create()
    try { $expectedCatalogFingerprint = [BitConverter]::ToString($catalogSha.ComputeHash([Text.Encoding]::UTF8.GetBytes($catalogCanonical))).Replace('-', '') }
    finally { $catalogSha.Dispose() }
    if ($metadata.DoorCatalogFingerprint -cne $expectedCatalogFingerprint) {
        throw 'Cathedral door profile catalog fingerprint does not match its ordered mappings.'
    }
    $routeIds = [Collections.Generic.HashSet[long]]::new()
    foreach ($route in @($metadata.Routes)) {
        if (($route.RouteId -isnot [int] -and $route.RouteId -isnot [long]) -or $route.RouteId -lt 1 -or
            ($route.SourceLevelId -isnot [int] -and $route.SourceLevelId -isnot [long]) -or
            ($route.DestinationLevelId -isnot [int] -and $route.DestinationLevelId -isnot [long]) -or
            $route.SourceLevelId -lt 0 -or $route.DestinationLevelId -lt 0 -or
            [string]::IsNullOrWhiteSpace($route.RouteSymbol) -or
            $route.Direction -cnotin @('down', 'up') -or
            [string]::IsNullOrWhiteSpace($route.SourceLevelSymbol) -or
            [string]::IsNullOrWhiteSpace($route.DestinationLevelSymbol) -or
            -not $routeIds.Add([long]$route.RouteId)) {
            throw 'Cathedral door profile routes must contain eight unique typed route identities.'
        }
    }
    $contentRoot = Join-Path $root 'content'
    Assert-NoCathedralReparsePoint $contentRoot
    if (Test-Path -LiteralPath $sessionRoot) {
        foreach ($entry in Get-ChildItem -LiteralPath $sessionRoot -Force -Recurse -ErrorAction Stop) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cathedral door session storage contains a reparse point.' }
        }
    }
    foreach ($entry in Get-ChildItem -LiteralPath $contentRoot -Force -Recurse -ErrorAction Stop) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Compiled Cathedral door content contains a reparse point.' }
    }
    $treeHash = Get-CathedralContentTreeHash $contentRoot
    if ($treeHash -cne $metadata.PackFileHash) { throw 'The compiled Cathedral door pack hash does not match its published profile.' }
    return [pscustomobject]@{
        Metadata = $metadata; MetadataPath = $metadataPath; ContentRoot = $contentRoot
        MetadataHash = (Get-FileSha256 $metadataPath).ToUpperInvariant()
        ContentTreeHash = $treeHash
    }
}

function Initialize-CathedralDoorPlaytestSession($Profile, [string]$Session) {
    # Called only while the ordinary exclusive launcher lock is held.
    $markerPath = Join-Path $Session 'cathedral-door-session.json'
    if (Test-Path -LiteralPath $markerPath) {
        $marker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json
        if (($marker.FormatVersion -isnot [int] -and $marker.FormatVersion -isnot [long]) -or $marker.FormatVersion -ne 1 -or $marker.ProfileKind -cne 'cathedral-doors-playtest' -or
            $marker.AdapterId -cne 'devilution.diablo.cathedral-doors.v1' -or
            $marker.MetadataHash -cne $Profile.MetadataHash -or $marker.ContentTreeHash -cne $Profile.ContentTreeHash) {
            throw 'Cathedral door profile changed; use a fresh session instead of mixing existing saves.'
        }
    } else {
        if (Get-ChildItem -LiteralPath $Session -Force | Where-Object Name -ne 'launcher.lock') {
            throw 'An unmarked existing save profile must never become a Cathedral door session.'
        }
        $stream = [IO.File]::Open($markerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
        $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
        try {
            $writer.Write(([ordered]@{ FormatVersion = 1; ProfileKind = 'cathedral-doors-playtest'; AdapterId = 'devilution.diablo.cathedral-doors.v1'; MetadataHash = $Profile.MetadataHash; ContentTreeHash = $Profile.ContentTreeHash } | ConvertTo-Json))
        } finally { $writer.Dispose() }
    }
}

function Get-CathedralNativePopulationProfile([string]$Directory, [string]$Session) {
    # This selector is intentionally pinned to the reviewed offline profile artifact.
    $root = [IO.Path]::GetFullPath($Directory).TrimEnd('\', '/')
    $sessionRoot = [IO.Path]::GetFullPath($Session)
    $expectedRoot = [IO.Path]::GetFullPath((Join-Path $repositoryRoot '.local/native-item-route-integrated-20261013/native-profile-r3')).TrimEnd('\', '/')
    if ($root.Contains('"') -or $sessionRoot.Contains('"') -or
        -not [string]::Equals($root, $expectedRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The native Cathedral selector accepts only the pinned native-profile-r3 artifact.'
    }
    Assert-NoCathedralReparsePoint $root
    Assert-NoCathedralReparsePoint $sessionRoot
    $allowedSessions = Join-Path $root 'sessions'
    if (-not $sessionRoot.StartsWith($allowedSessions.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Native Cathedral saves must be in a separate child directory under the pinned profile sessions directory.'
    }
    $metadataPath = Join-Path $root 'cathedral-native-population-playtest.json'
    Assert-NoCathedralReparsePoint $metadataPath
    if ((Get-FileSha256 $metadataPath).ToUpperInvariant() -cne 'A992857810C51CE2A802588D8F3386D94D4C6AA44127394553D1E797B9F82FC1') {
        throw 'The native Cathedral profile metadata does not match the reviewed publication.'
    }
    $allowedRootEntries = @('cathedral-native-population-playtest.json', 'content', 'native_cathedral_population', 'native_cathedral_runtime', 'sessions')
    foreach ($entry in Get-ChildItem -LiteralPath $root -Force -ErrorAction Stop) {
        if ($entry.Name -notin $allowedRootEntries -or $entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'The pinned native Cathedral profile root contains an unexpected entry.'
        }
    }
    $metadata = Get-Content -LiteralPath $metadataPath -Raw -ErrorAction Stop | ConvertFrom-Json
    $expectedFields = @(
        'formatVersion', 'adapterId', 'contentDirectory', 'contentId', 'contentVersion', 'contentManifestHash', 'packFileHash',
        'depthSeeds', 'entry', 'placementPolicy', 'nativePopulation', 'nativePopulationClaim', 'populationDirectory',
        'populationPackId', 'populationPackVersion', 'populationPackFileHash', 'runtimeDirectory', 'runtimePackId',
        'runtimePackVersion', 'runtimePackFileHash', 'populationMetadataFingerprint', 'populationMetadataManifestHash',
        'monsterRuntimeFingerprint', 'inventoryFootprintCanonicalSha256', 'itemSemanticsCanonicalSha256', 'semanticItemCount',
        'populationPolicy', 'nativeDepth', 'dungeonSeed', 'storySeed', 'heroClassSymbol', 'heroBaseLifeMaximum',
        'heroBaseManaMaximum', 'heroLightRadius', 'heroIdleFrames', 'preEntryFutureX', 'preEntryFutureY',
        'preEntryLevelChanging', 'preEntryLevelLoading', 'levels', 'routes', 'doorProfileId', 'doorProfileRevision',
        'doorCatalogFingerprint', 'doorMappings')
    $actualFields = @($metadata.PSObject.Properties | ForEach-Object { $_.Name })
    if ($actualFields.Count -ne $expectedFields.Count -or
        [string]::Join("`n", $actualFields) -cne [string]::Join("`n", $expectedFields)) {
        throw 'The native Cathedral profile metadata fields do not match the closed reviewed schema.'
    }
    if (($metadata.formatVersion -isnot [int] -and $metadata.formatVersion -isnot [long]) -or $metadata.formatVersion -ne 1 -or
        $metadata.adapterId -cne 'devilution.diablo.cathedral-native-population.v1' -or
        $metadata.contentDirectory -cne 'content' -or $metadata.contentId -cne 'godevilution.cathedral-doors-playtest' -or
        $metadata.contentVersion -cne '0.1.0' -or $metadata.contentManifestHash -cne 'f669a75956485892092e4d0ad241903d21975629fff886b55881d8660caecffb' -or
        $metadata.packFileHash -cne '55E6931A6860EE0BBCA81E5F502EC6CE76A76E3758F2EDDF5EAC110F31147078' -or
        $metadata.nativePopulation -isnot [bool] -or -not $metadata.nativePopulation -or
        $metadata.nativePopulationClaim -isnot [bool] -or $metadata.nativePopulationClaim -or
        $metadata.placementPolicy -cne 'none' -or $metadata.entry -cne 'main' -or
        $metadata.populationDirectory -cne 'native_cathedral_population' -or
        $metadata.populationPackId -cne 'godevilution.cathedral-native-population-metadata' -or
        $metadata.populationPackVersion -cne '1.0.0' -or
        $metadata.populationPackFileHash -cne '64B4C2542DEC7952F5FEDF4B49D80C788C3E1B4891F064BCBF9F0384E435956D' -or
        $metadata.runtimeDirectory -cne 'native_cathedral_runtime' -or
        $metadata.runtimePackId -cne 'godevilution.cathedral-native-runtime' -or
        $metadata.runtimePackVersion -cne '1.0.0' -or
        $metadata.runtimePackFileHash -cne 'ECF1AA82AA9BF70A19230112E57C1C69D1A40BA0EAE4AD057EA4BF9C6E9066F2' -or
        $metadata.populationMetadataFingerprint -cne '53DBE0F0F771533DCBC42265CD878498680A3D502BD812A10B789628DF3219A2' -or
        $metadata.populationMetadataManifestHash -cne '27fa9d623c00cc7ed24f030b687fd58484d4a95aea1b387df99b522ee3891c08' -or
        $metadata.monsterRuntimeFingerprint -cne 'BBE0451DE5794803A73C32300157D345B75B516D0C3BAD3F61A53CC51B6E30B9' -or
        $metadata.inventoryFootprintCanonicalSha256 -cne '3B0F0D99908D39AA592DC9B21B3C68BB9D42520CD7530FD4AD3FD9BB92B3B1CD' -or
        $metadata.itemSemanticsCanonicalSha256 -cne '45A6194CA54BBB16D905B101DB495E08093D3746963B29535E1D8BC38098A2EB' -or
        ($metadata.semanticItemCount -isnot [int] -and $metadata.semanticItemCount -isnot [long]) -or $metadata.semanticItemCount -ne 110 -or
        $metadata.populationPolicy -cne 'original-diablo-single-player-normal-rogue-l1-main' -or
        $metadata.nativeDepth -ne 1 -or $metadata.dungeonSeed -ne 2588 -or $metadata.storySeed -ne 324508639 -or
        $metadata.heroClassSymbol -cne 'rogue' -or $metadata.heroBaseLifeMaximum -ne 2880 -or $metadata.heroBaseManaMaximum -ne 1440 -or
        $metadata.heroLightRadius -ne 8 -or $metadata.heroIdleFrames -ne 8 -or
        $metadata.preEntryFutureX -ne 57 -or $metadata.preEntryFutureY -ne 40 -or
        $metadata.preEntryLevelChanging -isnot [bool] -or -not $metadata.preEntryLevelChanging -or
        $metadata.preEntryLevelLoading -isnot [bool] -or -not $metadata.preEntryLevelLoading -or
        @($metadata.depthSeeds).Count -ne 4 -or @($metadata.levels).Count -ne 4 -or @($metadata.routes).Count -ne 8 -or
        $metadata.doorProfileId -cne 'original-diablo.cathedral-doors' -or
        $metadata.doorProfileRevision -ne 1 -or $metadata.doorCatalogFingerprint -cne '09C1F609164A55FCEFBA2722D459F790817B8F4056EF3E57905125F583301E69' -or
        @($metadata.doorMappings).Count -ne 4) {
        throw 'The native Cathedral profile does not match the pinned Rogue L1 population contract.'
    }
    $expectedSeeds = @(2588, 2588, 1, 4294967295)
    $expectedLevelSymbols = @('cathedral', 'cathedral_depth_2', 'cathedral_depth_3', 'cathedral_depth_4')
    for ($index = 0; $index -lt 4; $index++) {
        $level = $metadata.levels[$index]
        $seed = $metadata.depthSeeds[$index]
        if (($seed -isnot [int] -and $seed -isnot [long]) -or $seed -ne $expectedSeeds[$index] -or
            ($level.depth -isnot [int] -and $level.depth -isnot [long]) -or
            ($level.levelId -isnot [int] -and $level.levelId -isnot [long]) -or
            ($level.dungeonSeed -isnot [int] -and $level.dungeonSeed -isnot [long]) -or
            $level.depth -ne ($index + 1) -or $level.levelId -ne ($index + 1) -or
            $level.levelSymbol -cne $expectedLevelSymbols[$index] -or $level.entry -cne 'main' -or
            $level.dungeonSeed -ne $seed) {
            throw 'Native Cathedral depth rows must match the pinned ordered L1-L4 seed table.'
        }
    }
    $contentRoot = Join-Path $root $metadata.contentDirectory
    $populationRoot = Join-Path $root $metadata.populationDirectory
    $runtimeRoot = Join-Path $root $metadata.runtimeDirectory
    foreach ($packRoot in @($contentRoot, $populationRoot, $runtimeRoot)) {
        Assert-NoCathedralReparsePoint $packRoot
        if (-not (Test-Path -LiteralPath $packRoot -PathType Container)) { throw 'A pinned native Cathedral content pack is missing.' }
        foreach ($entry in Get-ChildItem -LiteralPath $packRoot -Force -Recurse -ErrorAction Stop) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Native Cathedral content packs cannot contain reparse points.' }
        }
    }
    foreach ($pack in @(
        @{ Root=$contentRoot; Id=$metadata.contentId; Version=$metadata.contentVersion },
        @{ Root=$populationRoot; Id=$metadata.populationPackId; Version=$metadata.populationPackVersion },
        @{ Root=$runtimeRoot; Id=$metadata.runtimePackId; Version=$metadata.runtimePackVersion })) {
        $manifestPath = Join-Path $pack.Root 'content-pack.json'
        $manifest = Get-Content -LiteralPath $manifestPath -Raw -ErrorAction Stop | ConvertFrom-Json
        if (($manifest.formatVersion -isnot [int] -and $manifest.formatVersion -isnot [long]) -or $manifest.formatVersion -ne 1 -or
            $manifest.id -cne $pack.Id -or $manifest.version -cne $pack.Version) {
            throw 'A native Cathedral pack manifest does not match the pinned profile.'
        }
    }
    if ((Get-CathedralContentTreeHash $contentRoot) -cne $metadata.packFileHash -or
        (Get-CathedralContentTreeHash $populationRoot) -cne $metadata.populationPackFileHash -or
        (Get-CathedralContentTreeHash $runtimeRoot) -cne $metadata.runtimePackFileHash) {
        throw 'A native Cathedral content, population, or runtime pack hash changed.'
    }
    if (Test-Path -LiteralPath $sessionRoot) {
        foreach ($entry in Get-ChildItem -LiteralPath $sessionRoot -Force -Recurse -ErrorAction Stop) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Native Cathedral session storage cannot contain reparse points.' }
        }
    }
    return [pscustomobject]@{
        Metadata = $metadata; MetadataPath = $metadataPath; ContentRoot = $contentRoot
        PopulationRoot = $populationRoot; RuntimeRoot = $runtimeRoot
        MetadataHash = (Get-FileSha256 $metadataPath).ToUpperInvariant()
        ContentTreeHash = (Get-CathedralContentTreeHash $contentRoot)
        PopulationTreeHash = (Get-CathedralContentTreeHash $populationRoot)
        RuntimeTreeHash = (Get-CathedralContentTreeHash $runtimeRoot)
    }
}

function Initialize-CathedralNativePopulationSession($Profile, [string]$Session, [bool]$Progression = $false, [bool]$DepthProgression = $false) {
    # A separate marker prevents native content from adopting any earlier Cathedral save.
    if ($Progression -and $DepthProgression) { throw 'A native session cannot select both progression profile generations.' }
    $markerFile = if ($DepthProgression) { 'cathedral-native-depth-progression-session.json' } elseif ($Progression) { 'cathedral-native-progression-session.json' } else { 'cathedral-native-population-session.json' }
    $profileKind = if ($DepthProgression) { 'cathedral-native-depth-progression-playtest' } elseif ($Progression) { 'cathedral-native-progression-playtest' } else { 'cathedral-native-population-playtest' }
    $adapterId = if ($DepthProgression) { 'devilution.diablo.cathedral-native-depth-progression.v1' } elseif ($Progression) { 'devilution.diablo.cathedral-native-progression.v1' } else { 'devilution.diablo.cathedral-native-population.v1' }
    $markerPath = Join-Path $Session $markerFile
    foreach ($otherMarker in (@('cathedral-session.json', 'cathedral-door-session.json', 'cathedral-native-population-session.json', 'cathedral-native-progression-session.json', 'cathedral-native-depth-progression-session.json') | Where-Object { $_ -ne $markerFile })) {
        if (Test-Path -LiteralPath (Join-Path $Session $otherMarker)) {
            throw 'A save marker from another Cathedral profile cannot be reused by the native population profile.'
        }
    }
    if (Test-Path -LiteralPath $markerPath) {
        $marker = Get-Content -LiteralPath $markerPath -Raw -ErrorAction Stop | ConvertFrom-Json
        $markerFields = @($marker.PSObject.Properties | ForEach-Object { $_.Name })
        if ($markerFields.Count -ne 7 -or
            [string]::Join("`n", $markerFields) -cne "FormatVersion`nProfileKind`nAdapterId`nMetadataHash`nContentTreeHash`nPopulationTreeHash`nRuntimeTreeHash" -or
            ($marker.FormatVersion -isnot [int] -and $marker.FormatVersion -isnot [long]) -or $marker.FormatVersion -ne 1 -or
            $marker.ProfileKind -cne $profileKind -or
            $marker.AdapterId -cne $adapterId -or
            $marker.MetadataHash -cne $Profile.MetadataHash -or $marker.ContentTreeHash -cne $Profile.ContentTreeHash -or
            $marker.PopulationTreeHash -cne $Profile.PopulationTreeHash -or $marker.RuntimeTreeHash -cne $Profile.RuntimeTreeHash) {
            throw 'The pinned native Cathedral profile changed; use a fresh session instead of mixing saves.'
        }
    } else {
        if (Get-ChildItem -LiteralPath $Session -Force | Where-Object Name -ne 'launcher.lock') {
            throw 'An unmarked existing save profile must never become a native Cathedral session.'
        }
        $stream = [IO.File]::Open($markerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
        $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
        try {
            $writer.Write(([ordered]@{
                FormatVersion = 1; ProfileKind = $profileKind
                AdapterId = $adapterId
                MetadataHash = $Profile.MetadataHash; ContentTreeHash = $Profile.ContentTreeHash
                PopulationTreeHash = $Profile.PopulationTreeHash; RuntimeTreeHash = $Profile.RuntimeTreeHash
            } | ConvertTo-Json))
        } finally { $writer.Dispose() }
    }
}

function Initialize-CathedralPlaytestSession($Profile, [string]$Session) {
    # Called only while the ordinary exclusive launcher lock is held.
    $markerPath = Join-Path $Session 'cathedral-session.json'
    if (Test-Path -LiteralPath $markerPath) {
        $marker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json
        if ($marker.FormatVersion -ne 1 -or $marker.MetadataHash -cne $Profile.MetadataHash -or
            $marker.ContentTreeHash -cne $Profile.ContentTreeHash) {
            throw 'Cathedral profile changed; use a fresh session instead of mixing existing saves.'
        }
    } else {
        if (Get-ChildItem -LiteralPath $Session -Force | Where-Object Name -ne 'launcher.lock') {
            throw 'An unmarked existing save profile must never become a Cathedral session.'
        }
        $stream = [IO.File]::Open($markerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
        $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
        try {
            $writer.Write(([ordered]@{ FormatVersion = 1; MetadataHash = $Profile.MetadataHash; ContentTreeHash = $Profile.ContentTreeHash } | ConvertTo-Json))
        } finally { $writer.Dispose() }
    }
}

function Get-PerformanceMetricSummary([double[]]$Values) {
    if ($Values.Count -lt 1) { throw 'Performance metrics require nonempty samples.' }
    foreach ($value in $Values) {
        if ([double]::IsNaN($value) -or [double]::IsInfinity($value) -or $value -lt 0) {
            throw 'Performance metrics must be finite and nonnegative.'
        }
    }
    $sorted = @($Values | Sort-Object)
    return [pscustomobject]@{
        Count = $sorted.Count
        MinimumMilliseconds = $sorted[0]
        MeanMilliseconds = ($Values | Measure-Object -Average).Average
        P50Milliseconds = $sorted[[int][Math]::Ceiling($sorted.Count * 0.50) - 1]
        P95Milliseconds = $sorted[[int][Math]::Ceiling($sorted.Count * 0.95) - 1]
        P99Milliseconds = $sorted[[int][Math]::Ceiling($sorted.Count * 0.99) - 1]
        MaximumMilliseconds = $sorted[-1]
    }
}

function Select-PerformancePublicFields($Value, [string[]]$Names) {
    if ($null -eq $Value) { throw 'Performance metadata is missing.' }
    $members = if ($Value -is [Collections.IDictionary]) { @($Value.Keys) } else { @($Value.PSObject.Properties.Name) }
    foreach ($member in $members) {
        if ($member -notin $Names) { throw 'Performance metadata contains an unexpected field.' }
    }
    $projected = [ordered]@{}
    foreach ($name in $Names) { $projected[$name] = $Value.$name }
    return [pscustomobject]$projected
}

function Assert-GodotPerformanceEvidence($Evidence, [int]$Participants, [string]$Mode, [string]$ContentHash, [string]$RulesetHash, [bool]$Headless) {
    if ($null -eq $Evidence -or $Evidence.SchemaVersion -ne '1' -or $Evidence.CaptureState -ne 'stopped' -or
        -not $Evidence.Outcome.Succeeded -or $Evidence.Outcome.Kind -ne 'workload-complete' -or
        -not $Evidence.Quality.IsValid -or -not $Evidence.Quality.OriginalIdentityUnchanged -or
        -not $Evidence.Quality.ParticipantCountMatches -or $Evidence.DroppedSampleCount -ne 0 -or
        $Evidence.NonMonotonicTimestampCount -ne 0 -or $Evidence.InvalidTimestampCount -ne 0 -or
        $Evidence.SampleCount -lt 2 -or $Evidence.SampleCount -gt 4096 -or
        @($Evidence.Samples).Count -ne $Evidence.SampleCount -or
        $Evidence.MeasuredDurationMilliseconds -lt 15000 -or $Evidence.MeasuredDurationMilliseconds -gt 60000 -or
        [double]::IsNaN([double]$Evidence.MeasuredDurationMilliseconds) -or
        $Evidence.WarmupMilliseconds -ne 0 -or $Evidence.MeasurementWindowMilliseconds -ne 60000) {
        throw 'Incomplete, invalid or truncated Godot performance evidence is not a baseline.'
    }
    $identity = $Evidence.ServerIdentity
    $configuration = $Evidence.Configuration
    if ($identity.GameMode -ne $Mode -or $identity.TickRateHz -ne 20 -or
        $identity.ProtocolSchemaVersion -ne '0.2.0' -or $identity.ContentManifestHash -cne $ContentHash -or
        $identity.RulesetIdentityHash -cne $RulesetHash -or $configuration.ParticipantCount -ne $Participants -or
        $configuration.ContentManifestHash -cne $ContentHash -or $configuration.RulesetIdentityHash -cne $RulesetHash -or
        $configuration.ProtocolSchemaVersion -ne '0.2.0' -or $configuration.BuildConfiguration -ne 'Debug' -or
        $configuration.FrameCap -ne 60 -or $configuration.Headless -ne $Headless -or
        $configuration.EngineVersion -notmatch '^4\.7\.' -or $configuration.Viewport -notmatch '^\d+x\d+$' -or
        [string]::IsNullOrWhiteSpace($configuration.Runtime) -or [string]::IsNullOrWhiteSpace($configuration.OperatingSystem) -or
        [string]::IsNullOrWhiteSpace($configuration.Architecture) -or [string]::IsNullOrWhiteSpace($configuration.DisplayServer) -or
        ($Headless -ne ($configuration.DisplayServer -eq 'headless'))) {
        throw 'Godot performance identity/configuration did not match the actual workload.'
    }
    if (-not $Headless -and ([string]::IsNullOrWhiteSpace($configuration.Renderer) -or
        [string]::IsNullOrWhiteSpace($configuration.Device) -or [string]::IsNullOrWhiteSpace($configuration.VsyncMode))) {
        throw 'Rendered Godot performance evidence requires actual renderer/device/pacing metadata.'
    }
    $publicConfigurationFields = @(
        'ClientBuildId', 'ProtocolSchemaVersion', 'ContentManifestHash', 'RulesetIdentityHash',
        'Renderer', 'Device', 'Viewport', 'VsyncEnabled', 'FrameCap', 'Headless', 'EngineVersion',
        'ParticipantCount', 'RenderingDriver', 'DisplayServer', 'OperatingSystem', 'OperatingSystemVersion',
        'OperatingSystemFeatures', 'VsyncMode', 'Runtime', 'RuntimeOperatingSystem', 'Architecture',
        'BuildConfiguration', 'WindowPosition', 'WindowMode', 'WindowCanDraw', 'WindowFocusedAtStart')
    if ($null -ne $configuration.PSObject.Properties['RuntimeAssemblies']) { $publicConfigurationFields += 'RuntimeAssemblies' }
    $publicConfiguration = Select-PerformancePublicFields $configuration $publicConfigurationFields
    $publicIdentity = Select-PerformancePublicFields $identity @(
        'BuildId', 'ProtocolSchemaVersion', 'ContentManifestHash', 'RulesetIdentityHash', 'TickRateHz', 'GameMode')
    $processFields = @('WorkingSetBytes', 'PeakWorkingSetBytes', 'LastGcHeapSizeBytes', 'TotalProcessorTimeMilliseconds')
    $startup = Select-PerformancePublicFields $Evidence.StartupProcess $processFields
    $final = Select-PerformancePublicFields $Evidence.FinalProcess $processFields
    foreach ($process in @($startup, $final)) {
        foreach ($field in $processFields) {
            if ($null -eq $process.$field -or [double]::IsNaN([double]$process.$field) -or
                [double]::IsInfinity([double]$process.$field) -or [double]$process.$field -lt 0) {
                throw 'Godot process observations must be available, finite and nonnegative.'
            }
        }
        if ($process.PeakWorkingSetBytes -lt $process.WorkingSetBytes) { throw 'Godot process working-set observations are inconsistent.' }
    }
    if ($final.TotalProcessorTimeMilliseconds -lt $startup.TotalProcessorTimeMilliseconds) {
        throw 'Godot process CPU counters moved backwards.'
    }
    $callbacks = @()
    $intervals = @()
    for ($index = 0; $index -lt $Evidence.Samples.Count; $index++) {
        $sample = $Evidence.Samples[$index]
        if ($null -eq $sample.ProcessCallbackMilliseconds -or
            (($index -eq 0) -ne ($null -eq $sample.CallbackIntervalMilliseconds))) {
            throw 'Godot callback boundaries are missing or include the pre-measurement gap.'
        }
        $callbacks += [double]$sample.ProcessCallbackMilliseconds
        if ($index -gt 0) {
            if ([double]$sample.CallbackIntervalMilliseconds -le 0) { throw 'Godot callback intervals must be positive.' }
            $intervals += [double]$sample.CallbackIntervalMilliseconds
        }
    }
    return [pscustomobject]@{
        MeasuredDurationMilliseconds = $Evidence.MeasuredDurationMilliseconds
        Configuration = $publicConfiguration
        ServerIdentity = $publicIdentity
        ProcessCallback = Get-PerformanceMetricSummary $callbacks
        CallbackInterval = Get-PerformanceMetricSummary $intervals
        StartupProcess = $startup
        FinalProcess = $final
        ProcessCpuDeltaMilliseconds = $final.TotalProcessorTimeMilliseconds - $startup.TotalProcessorTimeMilliseconds
    }
}

function Get-CanonicalPath([string]$Path) {
    return [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $Path -ErrorAction Stop).ProviderPath)
}

function Assert-PathWithinRepository([string]$Path, [string]$Purpose) {
    $root = [IO.Path]::GetFullPath($repositoryRoot).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $candidate = [IO.Path]::GetFullPath($Path)
    if (-not $candidate.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
        throw "$Purpose must remain inside the repository: $candidate"
    }
    return $candidate
}

function Get-ProjectRelativePath([string]$Root, [string]$Path) {
    $rootPrefix = [IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $fullPath = [IO.Path]::GetFullPath($Path)
    if ($fullPath.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) -eq $rootPrefix.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)) {
        return ''
    }
    if (-not $fullPath.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "A project file escaped its source root: $fullPath"
    }
    return $fullPath.Substring($rootPrefix.Length).Replace('\', '/')
}

function Assert-NoReparsePoint([IO.FileSystemInfo]$Item, [string]$Purpose) {
    if (($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "$Purpose contains a reparse point, which is not permitted: $($Item.FullName)"
    }
}

function Assert-NoReparseAncestry([string]$Path, [string]$Purpose) {
    $current = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    while ($null -ne $current) {
        Assert-NoReparsePoint $current $Purpose
        $current = if ($current -is [IO.FileInfo]) { $current.Directory } else { $current.Parent }
    }
}

function Read-PublishedNativeSetup([string]$RepositoryRoot, [string]$StatePath, [switch]$WithoutLease) {
    # Share the publication mutex until the selected generation has a reader lease.
    $sceneRoot = Join-Path $RepositoryRoot 'godot-client/Devilution.Client/assets/native-scenes'
    $lockPath = Join-Path $sceneRoot '.native-art-publication.lock'
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try {
            $publication = [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None')
            break
        } catch [IO.IOException] {
            if ($wait.Elapsed.TotalSeconds -ge 30) { throw }
            Start-Sleep -Milliseconds 25
        }
    }
    try {
        $state = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json
        $lease = $null
        if (-not $WithoutLease) {
            if ($state.scenePack -notmatch '^res://assets/native-scenes/setup-[0-9a-f]{16}(-[0-9a-f]{32})?/native-scene-catalog\.json$') {
                throw 'Native setup did not select a published scene pack.'
            }
            $catalog = Join-Path $RepositoryRoot ('godot-client/Devilution.Client/' + $state.scenePack.Substring('res://'.Length))
            if (-not (Test-Path -LiteralPath $catalog -PathType Leaf)) { throw "The published scene catalog disappeared: $catalog" }
            $lease = [IO.File]::Open((Join-Path (Split-Path $catalog -Parent) '.lease'), 'OpenOrCreate', 'Read', 'Read')
        }
        return @{ State = $state; Lease = $lease }
    } finally {
        $publication.Dispose()
    }
}

function Test-IncludeIsolatedProjectEntry([string]$Root, [IO.FileSystemInfo]$Entry) {
    if ($Entry.Name -in @('.native-art-current', '.native-art-builds', '.native-art-publication.lock', '.lease')) { return $false }
    if ($Entry -isnot [IO.DirectoryInfo] -or $Entry.Name -notlike '*setup-*') { return $true }

    $relative = Get-ProjectRelativePath $Root $Entry.FullName
    if ($relative -match '^assets/native-(players|scenes|towners|objects|monsters|items|missiles|ui|audio|movies)/\.\.?setup-[0-9a-f]{16}(-[0-9a-f]{32})?(\.staging-[0-9a-f]{32})?$') {
        return $false
    }
    if ($relative -notmatch '^assets/native-(?<kind>players|scenes|towners|objects|monsters|items|missiles|ui|audio|movies)/setup-[0-9a-f]{16}(-[0-9a-f]{32})?$') {
        return $true
    }
    $kind = $Matches.kind.TrimEnd('s').ToUpperInvariant()
    $catalog = [Environment]::GetEnvironmentVariable("GODEVILUTION_NATIVE_$($kind)_PACK")
    # Setup can reclaim other generations while we hash and copy the selected, leased packs.
    return $null -ne $catalog -and $catalog.StartsWith("res://$relative/", [StringComparison]::OrdinalIgnoreCase)
}

function Get-IsolatedProjectFiles([string]$Root) {
    $rootInfo = Get-Item -LiteralPath $Root -Force -ErrorAction Stop
    Assert-NoReparsePoint $rootInfo 'The client source project'
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push([IO.DirectoryInfo]$rootInfo)
    $files = [Collections.Generic.List[IO.FileInfo]]::new()
    while ($pending.Count -gt 0) {
        $directory = $pending.Pop()
        foreach ($entry in $directory.EnumerateFileSystemInfos('*', [IO.SearchOption]::TopDirectoryOnly)) {
            if (-not (Test-IncludeIsolatedProjectEntry $Root $entry)) { continue }
            Assert-NoReparsePoint $entry 'The client source project'
            if ($entry -is [IO.DirectoryInfo]) {
                if ($entry.Name -in @('.godot', 'bin', 'obj')) { continue }
                $pending.Push([IO.DirectoryInfo]$entry)
                continue
            }
            if ($entry.Name -like '*.csproj.old') { continue }
            $files.Add([IO.FileInfo]$entry)
        }
    }
    return $files
}

function Get-ProjectTreeHash([string]$Root) {
    $manifest = [Text.StringBuilder]::new()
    foreach ($file in (Get-IsolatedProjectFiles $Root | Sort-Object FullName)) {
        $relative = Get-ProjectRelativePath $Root $file.FullName
        $stream = $null
        $fileSha = $null
        try {
            $stream = [IO.File]::OpenRead($file.FullName)
            $fileSha = [Security.Cryptography.SHA256]::Create()
            $hash = ([BitConverter]::ToString($fileSha.ComputeHash($stream)).Replace('-', '')).ToLowerInvariant()
        } finally {
            if ($null -ne $fileSha) { $fileSha.Dispose() }
            if ($null -ne $stream) { $stream.Dispose() }
        }
        [void]$manifest.Append($relative).Append("`0").Append($file.Length).Append("`0").Append($hash).Append("`n")
    }
    $bytes = [Text.Encoding]::UTF8.GetBytes($manifest.ToString())
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '')).ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

function Get-FileSha256([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    $stream = [IO.File]::OpenRead($Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '')).ToLowerInvariant()
    } finally {
        $sha.Dispose()
        $stream.Dispose()
    }
}

function Get-GodotCanonicalLocationSha256([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path) -or -not [IO.Path]::IsPathRooted($Path)) {
        throw 'A staged assembly must have an absolute path.'
    }
    try { $canonicalPath = [IO.Path]::GetFullPath($Path) }
    catch { throw 'A staged assembly path could not be normalized.' }
    $pathRoot = [IO.Path]::GetPathRoot($canonicalPath)
    $directorySeparator = [IO.Path]::DirectorySeparatorChar.ToString()
    $alternateSeparator = [IO.Path]::AltDirectorySeparatorChar.ToString()
    while ($canonicalPath.Length -gt $pathRoot.Length -and
        ($canonicalPath.EndsWith($directorySeparator, [StringComparison]::Ordinal) -or
            $canonicalPath.EndsWith($alternateSeparator, [StringComparison]::Ordinal))) {
        $canonicalPath = $canonicalPath.Substring(0, $canonicalPath.Length - 1)
    }
    if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
        $canonicalPath = $canonicalPath.ToUpperInvariant()
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($canonicalPath)
        return ([BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '')).ToLowerInvariant()
    } finally { $sha.Dispose() }
}

function Get-GodotRuntimeAssemblyModuleVersionId([byte[]]$ImageBytes) {
    if ($null -eq $ImageBytes -or $ImageBytes.Length -eq 0) {
        throw 'A staged managed assembly image is empty.'
    }
    try {
        if ($PSVersionTable.PSEdition -eq 'Desktop') {
            $assembly = [Reflection.Assembly]::ReflectionOnlyLoad($ImageBytes)
            $moduleVersionId = $assembly.ManifestModule.ModuleVersionId
        } elseif ($PSVersionTable.PSEdition -eq 'Core') {
            $imageStream = [IO.MemoryStream]::new($ImageBytes, $false)
            $peReader = $null
            try {
                $peReader = [System.Reflection.PortableExecutable.PEReader]::new($imageStream)
                $metadataReader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($peReader)
                $moduleDefinition = $metadataReader.GetModuleDefinition()
                $moduleVersionId = $metadataReader.GetGuid($moduleDefinition.Mvid)
            } finally {
                if ($null -ne $peReader) { $peReader.Dispose() }
                $imageStream.Dispose()
            }
        } else {
            throw 'The current PowerShell edition cannot read managed assembly metadata.'
        }
    } catch {
        throw 'A staged assembly MVID could not be read from its image.'
    }
    if ($moduleVersionId -eq [guid]::Empty) { throw 'A staged assembly has an empty MVID.' }
    return $moduleVersionId.ToString('D')
}

function Get-GodotRuntimeAssemblyManifest([string]$ClientProjectDirectory) {
    if ([string]::IsNullOrWhiteSpace($ClientProjectDirectory)) {
        throw 'The staged Godot client project path is missing.'
    }
    try {
        $clientRoot = [IO.Path]::GetFullPath($ClientProjectDirectory).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
        $runtimeDirectory = [IO.Path]::GetFullPath((Join-Path $clientRoot '.godot/mono/temp/bin/Debug'))
    } catch { throw 'The staged Godot Debug output directory could not be resolved.' }
    $rootPrefix = $clientRoot + [IO.Path]::DirectorySeparatorChar
    if (-not $runtimeDirectory.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase) -or
        -not (Test-Path -LiteralPath $runtimeDirectory -PathType Container)) {
        throw 'The staged Godot Debug output directory is missing or escaped its project.'
    }

    $manifest = @()
    # The independently qualified local Godot 4.7.2 runtime resolves both client roles from memory and binds their staged images by MVID.
    foreach ($assemblyInput in @(
        [pscustomobject]@{ Role = 'client'; FileName = 'Devilution.Client.dll' },
        [pscustomobject]@{ Role = 'client-protocol'; FileName = 'Devilution.Client.Protocol.dll' })) {
        $assemblyPath = Join-Path $runtimeDirectory $assemblyInput.FileName
        if (-not (Test-Path -LiteralPath $assemblyPath -PathType Leaf)) {
            throw 'A required staged Debug client assembly is missing.'
        }
        $stream = $null
        $imageStream = $null
        try {
            $stream = [IO.File]::Open($assemblyPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            $imageStream = New-Object IO.MemoryStream
            $stream.CopyTo($imageStream)
            $imageBytes = $imageStream.ToArray()
            $assemblyName = [Reflection.AssemblyName]::GetAssemblyName($assemblyPath)
            $moduleVersionId = Get-GodotRuntimeAssemblyModuleVersionId $imageBytes
            $fileHash = [Security.Cryptography.SHA256]::Create()
            try { $fileSha256 = ([BitConverter]::ToString($fileHash.ComputeHash($imageBytes)).Replace('-', '')).ToLowerInvariant() }
            finally { $fileHash.Dispose() }
            if ($null -eq $assemblyName -or [string]::IsNullOrWhiteSpace($assemblyName.Name) -or
                $null -eq $assemblyName.Version -or [string]::IsNullOrWhiteSpace($assemblyName.FullName) -or
                $fileSha256 -notmatch '^[0-9a-f]{64}$') {
                throw 'A staged Debug client assembly has incomplete identity metadata.'
            }
            $manifest += [pscustomobject]@{
                Role = $assemblyInput.Role
                AssemblyName = $assemblyName.Name
                AssemblyVersion = $assemblyName.Version.ToString()
                FullName = $assemblyName.FullName
                ModuleVersionId = $moduleVersionId
                Configuration = 'Debug'
                Sha256 = $fileSha256
                FileName = $assemblyInput.FileName
                CanonicalLocationSha256 = Get-GodotCanonicalLocationSha256 $assemblyPath
                ImageBindingKind = 'StagedImageWithMatchingMvid'
                Path = [IO.Path]::GetFullPath($assemblyPath)
            }
        } catch {
            throw 'A staged Debug client assembly manifest could not be derived.'
        } finally {
            if ($null -ne $imageStream) { $imageStream.Dispose() }
            if ($null -ne $stream) { $stream.Dispose() }
        }
    }
    return $manifest
}

function Assert-GodotRuntimeAssemblyEvidence($Observations, $ExpectedManifest) {
    $observed = @($Observations)
    $expected = @($ExpectedManifest)
    $expectedRoles = @('client', 'client-protocol')
    if ($observed.Count -ne 2 -or $expected.Count -ne 2) {
        throw 'Godot runtime assembly evidence must contain exactly the two expected roles.'
    }
    $observationFields = @(
        'Role', 'AssemblyName', 'AssemblyVersion', 'FullName', 'ModuleVersionId',
        'HasConfigurationAttribute', 'Configuration', 'Sha256', 'FileName',
        'CanonicalLocationSha256', 'HasDebuggableAttribute', 'DebuggableModes',
        'OptimizationsDisabled', 'ImageBindingKind')
    $expectedByRole = @{}
    foreach ($entry in $expected) {
        $expectedFileName = if ($null -ne $entry -and $entry.Role -ceq 'client') { 'Devilution.Client.dll' } else { 'Devilution.Client.Protocol.dll' }
        $expectedMvid = [guid]::Empty
        if ($null -eq $entry -or $entry.Role -cnotin $expectedRoles -or $expectedByRole.ContainsKey([string]$entry.Role) -or
            [string]::IsNullOrWhiteSpace([string]$entry.Path) -or
            -not (Test-Path -LiteralPath $entry.Path -PathType Leaf) -or
            [string]$entry.Configuration -cne 'Debug' -or
            [string]$entry.ImageBindingKind -cne 'StagedImageWithMatchingMvid' -or
            [string]$entry.FileName -cne $expectedFileName -or
            [IO.Path]::GetFileName([string]$entry.Path) -cne $expectedFileName -or
            [string]::IsNullOrWhiteSpace([string]$entry.AssemblyName) -or
            [string]::IsNullOrWhiteSpace([string]$entry.AssemblyVersion) -or
            [string]::IsNullOrWhiteSpace([string]$entry.FullName) -or
            [string]$entry.Sha256 -notmatch '^[0-9a-fA-F]{64}$' -or
            [string]$entry.CanonicalLocationSha256 -notmatch '^[0-9a-fA-F]{64}$' -or
            -not [guid]::TryParseExact([string]$entry.ModuleVersionId, 'D', [ref]$expectedMvid) -or
            $expectedMvid -eq [guid]::Empty) {
            throw 'The expected Godot runtime assembly manifest is invalid.'
        }
        $expectedByRole[[string]$entry.Role] = $entry
    }
    foreach ($role in $expectedRoles) {
        if (-not $expectedByRole.ContainsKey($role)) { throw 'The expected Godot runtime assembly manifest is incomplete.' }
    }
    $observedRoles = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $validated = @()
    $disableOptimizations = [int][Enum]::Parse([type]'System.Diagnostics.DebuggableAttribute+DebuggingModes', 'DisableOptimizations')
    foreach ($item in $observed) {
        if ($null -eq $item -or $item -isnot [pscustomobject]) {
            throw 'Godot runtime assembly evidence contains an invalid record.'
        }
        $actualFields = @($item.PSObject.Properties | ForEach-Object { $_.Name })
        if ($actualFields.Count -ne $observationFields.Count -or
            @($observationFields | Where-Object { $_ -cnotin $actualFields }).Count -ne 0 -or
            @($actualFields | Where-Object { $_ -cnotin $observationFields }).Count -ne 0) {
            throw 'Godot runtime assembly evidence contains missing or unexpected fields.'
        }
        if ($item.Role -isnot [string] -or $item.Role -cnotin $expectedRoles -or -not $observedRoles.Add($item.Role)) {
            throw 'Godot runtime assembly evidence contains a duplicate or unknown role.'
        }
        $entry = $expectedByRole[$item.Role]
        foreach ($field in @('AssemblyName', 'AssemblyVersion', 'FullName', 'ModuleVersionId', 'Configuration', 'Sha256', 'FileName', 'CanonicalLocationSha256', 'ImageBindingKind')) {
            if ($item.$field -isnot [string] -or [string]::IsNullOrWhiteSpace($item.$field)) {
                throw 'Godot runtime assembly evidence contains an invalid string field.'
            }
        }
        foreach ($field in @('HasConfigurationAttribute', 'HasDebuggableAttribute', 'OptimizationsDisabled')) {
            if ($item.$field -isnot [bool]) { throw 'Godot runtime assembly evidence contains an invalid boolean field.' }
        }
        if ($item.DebuggableModes -isnot [int] -and $item.DebuggableModes -isnot [long]) {
            throw 'Godot runtime assembly DebuggableAttribute flags are not an integer.'
        }
        $debuggableModes = [long]$item.DebuggableModes
        if ($debuggableModes -lt 0 -or $debuggableModes -gt [int]::MaxValue -or
            $item.OptimizationsDisabled -ne (($debuggableModes -band $disableOptimizations) -ne 0)) {
            throw 'Godot runtime assembly DebuggableAttribute flags are inconsistent.'
        }
        $moduleVersionId = [guid]::Empty
        if (-not [guid]::TryParseExact($item.ModuleVersionId, 'D', [ref]$moduleVersionId) -or
            $moduleVersionId -eq [guid]::Empty -or $moduleVersionId.ToString('D') -ine $entry.ModuleVersionId -or
            -not $item.HasConfigurationAttribute -or $item.Configuration -cne 'Debug' -or
            -not $item.HasDebuggableAttribute -or -not $item.OptimizationsDisabled -or
            $item.ImageBindingKind -cne $entry.ImageBindingKind -or
            $item.AssemblyName -cne $entry.AssemblyName -or $item.AssemblyVersion -cne $entry.AssemblyVersion -or
            $item.FullName -cne $entry.FullName -or $item.FileName -cne $entry.FileName -or
            $item.Sha256 -inotmatch '^[0-9a-fA-F]{64}$' -or $item.Sha256 -ine $entry.Sha256 -or
            $item.CanonicalLocationSha256 -inotmatch '^[0-9a-fA-F]{64}$' -or
            $item.CanonicalLocationSha256 -ine $entry.CanonicalLocationSha256) {
            throw 'A loaded Godot runtime assembly does not match its fresh staged Debug image.'
        }
        $validated += [pscustomobject]@{
            Role = $item.Role
            AssemblyName = $item.AssemblyName
            AssemblyVersion = $item.AssemblyVersion
            FullName = $item.FullName
            ModuleVersionId = $item.ModuleVersionId
            HasConfigurationAttribute = $item.HasConfigurationAttribute
            Configuration = $item.Configuration
            Sha256 = $item.Sha256
            FileName = $item.FileName
            CanonicalLocationSha256 = $item.CanonicalLocationSha256
            HasDebuggableAttribute = $item.HasDebuggableAttribute
            DebuggableModes = [int]$item.DebuggableModes
            OptimizationsDisabled = $item.OptimizationsDisabled
            ImageBindingKind = $item.ImageBindingKind
        }
    }
    if ($observedRoles.Count -ne $expectedRoles.Count) { throw 'Godot runtime assembly evidence is missing a required role.' }
    return $validated
}
