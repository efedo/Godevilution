function Get-GodotImportCacheKey([string]$SourceHash, [string]$EngineBuild) {
    # The stage's source hash covers selected pack manifests and files, project.godot
    # and authored .import settings. It excludes generated files and the temp path.
    $bytes = [Text.Encoding]::UTF8.GetBytes("godot-import-v1`n$EngineBuild`n$SourceHash")
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Open-GodotImportCacheLock([string]$CacheRoot) {
    $lockPath = Join-Path $CacheRoot '.lock'
    if (Test-Path -LiteralPath $lockPath) { Assert-NoReparseAncestry $lockPath 'Godot import cache lock' }
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try { return [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None') }
        catch [IO.IOException] {
            # One slow editor import is allowed to finish before another launcher attempts reuse.
            if ($wait.Elapsed.TotalSeconds -ge 330) { throw }
            Start-Sleep -Milliseconds 100
        }
    }
}

function Test-GodotImportCacheArtifact([string]$Path) {
    # An archive is relative to res://. Never restore editor state, binaries, or arbitrary files.
    if ($Path -match '[:\\\x00-\x1f]|^/|/$|//|[ .](/|$)') {
        return $false
    }
    if ($Path.StartsWith('.godot/', [StringComparison]::Ordinal)) {
        return $Path -cmatch '^\.godot/(imported/[^/]+|uid_cache\.bin|global_script_class_cache\.cfg|extension_list\.cfg|\.gdignore)$'
    }
    return $Path -cmatch '\.(import|uid)$'
}

function Restore-GodotImportCache([string]$ArchivePath, [string]$Key, [string]$Stage) {
    if (-not [IO.File]::Exists($ArchivePath)) { return $false }
    Assert-NoReparseAncestry $ArchivePath 'Godot import cache entry'
    Assert-NoReparseAncestry $Stage 'Godot import destination'
    $scratch = Join-Path (Split-Path $Stage -Parent) ('.import-restore-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($scratch)
    try {
        try {
            $archive = [IO.Compression.ZipFile]::OpenRead($ArchivePath)
            try {
                $manifest = $archive.GetEntry('import-cache.txt')
                if ($null -eq $manifest -or $manifest.Length -gt 128) {
                    throw [IO.InvalidDataException]::new('The Godot import cache manifest is missing or invalid.')
                }
                $reader = [IO.StreamReader]::new($manifest.Open())
                try { $expected = $Key + '/' + ($archive.Entries.Count - 1); $actual = $reader.ReadToEnd() }
                finally { $reader.Dispose() }
                if ($actual -cne $expected) { throw [IO.InvalidDataException]::new('The cached import key or inventory changed.') }
                $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
                $imported = $false
                foreach ($entry in $archive.Entries) {
                    if ($entry -eq $manifest) { continue }
                    if (-not (Test-GodotImportCacheArtifact $entry.FullName) -or -not $names.Add($entry.FullName)) {
                        throw [IO.InvalidDataException]::new('Unexpected or duplicate Godot import artifact.')
                    }
                    $imported = $imported -or $entry.FullName.StartsWith('.godot/imported/', [StringComparison]::Ordinal)
                    $file = Join-Path $scratch $entry.FullName
                    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $file)
                    if ([IO.FileInfo]::new($file).Length -ne $entry.Length) {
                        throw [IO.InvalidDataException]::new("Truncated Godot import artifact: $($entry.FullName)")
                    }
                }
                if (-not $imported -or -not $names.Contains('.godot/uid_cache.bin')) {
                    throw [IO.InvalidDataException]::new('The cached Godot import is incomplete.')
                }
            } finally { $archive.Dispose() }
        } catch [IO.InvalidDataException], [IO.IOException] {
            Write-Warning "Rebuilding unreadable Godot import cache entry: $($_.Exception.Message)"
            return $false
        }

        # Install only after the complete archive has been read successfully.
        foreach ($name in $names) {
            if ($name.StartsWith('.godot/', [StringComparison]::Ordinal)) { continue }
            $file = Join-Path $Stage $name
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
            [IO.File]::Copy((Join-Path $scratch $name), $file, $true)
        }
        [IO.Directory]::Move((Join-Path $scratch '.godot'), (Join-Path $Stage '.godot'))
        return $true
    } finally {
        # The scratch directory is a fresh, generated child of this private stage's parent.
        [IO.Directory]::Delete($scratch, $true)
    }
}

function Publish-GodotImportCache([string]$CacheRoot, [string]$ArchivePath, [string]$Key, [string]$Stage) {
    $godot = Join-Path $Stage '.godot'
    $imported = Join-Path $godot 'imported'
    if (-not [IO.Directory]::Exists($imported) -or -not [IO.File]::Exists((Join-Path $godot 'uid_cache.bin'))) { return }
    $files = @(([IO.DirectoryInfo]$imported).EnumerateFiles())
    if ($files.Count -eq 0) { return }
    $files += [IO.DirectoryInfo]::new($godot).EnumerateFiles() | Where-Object {
        $_.Name -in @('uid_cache.bin', 'global_script_class_cache.cfg', 'extension_list.cfg', '.gdignore')
    }
    $files += Get-IsolatedProjectFiles $Stage | Where-Object { $_.Extension -in @('.import', '.uid') }

    $pending = Join-Path $CacheRoot ('.pending-' + [guid]::NewGuid().ToString('N'))
    try {
        $archive = [IO.Compression.ZipFile]::Open($pending, [IO.Compression.ZipArchiveMode]::Create)
        try {
            $manifest = [IO.StreamWriter]::new($archive.CreateEntry('import-cache.txt').Open())
            try { $manifest.Write("$Key/$($files.Count)") }
            finally { $manifest.Dispose() }
            foreach ($file in $files) {
                $name = Get-ProjectRelativePath $Stage $file.FullName
                Assert-NoReparsePoint $file 'Godot import output'
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, $file.FullName, $name, [IO.Compression.CompressionLevel]::NoCompression)
            }
        } finally { $archive.Dispose() }
        if ([IO.File]::Exists($ArchivePath)) { [IO.File]::Delete($ArchivePath) }
        [IO.File]::Move($pending, $ArchivePath)
    } finally {
        if ([IO.File]::Exists($pending)) { [IO.File]::Delete($pending) }
    }
}

function Invoke-GodotImportWithCache([string]$RepositoryRoot, $Staging, [string]$EngineVersion,
    [string]$EngineBuild, [bool]$UseCache, [scriptblock]$Import, [scriptblock]$Validate) {
    $record = [pscustomobject]@{ Status = 'Disabled'; Key = $null; ImportMilliseconds = 0; CacheMilliseconds = 0 }
    $Staging | Add-Member -NotePropertyName Import -NotePropertyValue $record -Force
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $cacheLock = $null
    try {
        if ($UseCache) {
            Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
            $cacheRoot = Join-Path $RepositoryRoot '.local/godot/import-cache'
            try {
                foreach ($directory in @($RepositoryRoot, (Join-Path $RepositoryRoot '.local'),
                    (Join-Path $RepositoryRoot '.local/godot'), $cacheRoot)) {
                    [void][IO.Directory]::CreateDirectory($directory)
                    Assert-NoReparseAncestry $directory 'Godot import cache'
                }
                $cacheLock = Open-GodotImportCacheLock $cacheRoot
            } catch [IO.IOException], [UnauthorizedAccessException] {
                Write-Warning "Godot import cache unavailable. Importing this private stage: $($_.Exception.Message)"
            }
        }
        if ($null -ne $cacheLock) {
            foreach ($scratch in [IO.Directory]::EnumerateFiles($cacheRoot, '.pending-*')) {
                if ([IO.Path]::GetFileName($scratch) -cmatch '^\.pending-[0-9a-f]{32}$') { [IO.File]::Delete($scratch) }
            }
            $record.Key = Get-GodotImportCacheKey $Staging.SourceHash $EngineBuild
            $archivePath = Join-Path $cacheRoot ($record.Key + '.zip')
            $record.Status = if (Restore-GodotImportCache $archivePath $record.Key $Staging.DestinationDirectory) { 'Hit' } else { 'Miss' }
            $record.CacheMilliseconds = $clock.ElapsedMilliseconds
        }

        if ($record.Status -eq 'Hit') {
            # The editor normally upgrades the SDK on import. Keep that edit private to this stage.
            $xml = Read-ProjectXml $Staging.StagedProject
            $xml.DocumentElement.SetAttribute('Sdk', "Godot.NET.Sdk/$EngineVersion")
            $xml.Save($Staging.StagedProject)
        } else {
            $clock.Restart()
            try { & $Import }
            finally { $record.ImportMilliseconds = $clock.ElapsedMilliseconds }
        }
        & $Validate
        if ($null -ne $cacheLock) {
            $clock.Restart()
            try {
                if ($record.Status -eq 'Miss') { Publish-GodotImportCache $cacheRoot $archivePath $record.Key $Staging.DestinationDirectory }
                if ([IO.File]::Exists($archivePath)) {
                    [IO.File]::SetLastWriteTimeUtc($archivePath, [datetime]::UtcNow)
                    # Keep the current and two recently used project keys. Running clients have private copies.
                    $old = Get-ChildItem -LiteralPath $cacheRoot -File -Filter '*.zip' |
                        Where-Object { $_.Name -cmatch '^[0-9a-f]{64}\.zip$' -and $_.FullName -cne $archivePath } |
                        Sort-Object LastWriteTimeUtc -Descending | Select-Object -Skip 2
                    foreach ($entry in $old) { [IO.File]::Delete($entry.FullName) }
                }
            } catch [IO.IOException], [UnauthorizedAccessException] {
                Write-Warning "Could not retain Godot import cache: $($_.Exception.Message)"
            } finally { $record.CacheMilliseconds += $clock.ElapsedMilliseconds }
        }
    } finally {
        if ($null -ne $cacheLock) { $cacheLock.Dispose() }
    }
}
