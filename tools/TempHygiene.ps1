function Import-LegacyGodotSettings {
    param([string]$AppData, [string]$LegacyCaptureParent)

    if ([string]::IsNullOrWhiteSpace($AppData)) { return }
    $relative = 'Godot/app_userdata/Godevilution Authoritative Client/settings.cfg'
    $destination = Join-Path $AppData $relative
    $profile = Split-Path -Parent $destination
    $marker = Join-Path $profile '.legacy-settings-migrated'
    if ([IO.File]::Exists($marker)) { return }

    if (-not [IO.File]::Exists($destination)) {
        $candidates = foreach ($capture in Get-ChildItem -LiteralPath $LegacyCaptureParent -Directory -Filter 'Godevilution-Godot-*' -ErrorAction SilentlyContinue) {
            if ($capture.Name -notmatch '^Godevilution-Godot-[a-f0-9]{32}$' -or
                ($capture.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
            $stages = Join-Path $capture.FullName 'engine-state'
            foreach ($stage in Get-ChildItem -LiteralPath $stages -Directory -Filter 'client-*' -ErrorAction SilentlyContinue) {
                if ($stage.Name -notmatch '^client-[1-4]$') { continue }
                $file = Get-Item -LiteralPath (Join-Path (Join-Path $stage.FullName 'AppData') $relative) -ErrorAction SilentlyContinue
                if ($file -isnot [IO.FileInfo]) { continue }
                $linked = ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0
                for ($ancestor = $file.Directory; $null -ne $ancestor -and $ancestor.FullName -ne $capture.FullName; $ancestor = $ancestor.Parent) {
                    $linked = $linked -or ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0
                }
                if ($null -ne $ancestor -and -not $linked) { $file }
            }
        }
        $latest = $candidates | Sort-Object -Property LastWriteTimeUtc, FullName -Descending | Select-Object -First 1
        if ($null -eq $latest) { return }

        [void][IO.Directory]::CreateDirectory($profile)
        $temporary = Join-Path $profile ('.legacy-settings-' + [guid]::NewGuid().ToString('N'))
        try {
            [IO.File]::Copy($latest.FullName, $temporary)
            # Two normal windows can start together. The first installed file takes precedence.
            try { [IO.File]::Move($temporary, $destination) }
            catch [IO.IOException] { if (-not [IO.File]::Exists($destination)) { throw } }
        } finally {
            [IO.File]::Delete($temporary)
        }
    }

    [IO.File]::Open($marker, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite).Dispose()
}

function Open-GodevilutionCleanupLock([string]$Path) {
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try { return [IO.File]::Open($Path, 'OpenOrCreate', 'ReadWrite', 'None') }
        catch [IO.IOException] {
            if ($wait.Elapsed.TotalSeconds -ge 30) { throw }
            Start-Sleep -Milliseconds 100
        }
    }
}

function Write-GodevilutionTempOwner([string]$Directory, [Diagnostics.Process]$Process, [switch]$Child) {
    $file = if ($Child) { "owner-$($Process.Id).pid" } else { 'owner.pid' }
    # A short-lived version probe can exit before its start time is available.
    $started = try { $Process.StartTime.ToUniversalTime().Ticks } catch { 0 }
    [IO.File]::WriteAllText((Join-Path $Directory $file), "$($Process.Id) $started")
}

function Test-GodevilutionOwnerGone([int]$ProcessId, [long]$StartedUtcTicks, [switch]$RecordedLater) {
    if ($ProcessId -le 0 -or $StartedUtcTicks -lt 0 -or $StartedUtcTicks -gt [DateTime]::MaxValue.Ticks) { return $false }
    try { $process = [Diagnostics.Process]::GetProcessById($ProcessId) }
    catch [ArgumentException] { return $true }
    catch { return $false }
    try {
        if ($process.HasExited) { return $true }
        if ($StartedUtcTicks -eq 0) { return $false }
        $started = $process.StartTime.ToUniversalTime().Ticks
        if ($RecordedLater) {
            # Legacy command logs name each run with its UTC creation second and PID.
            return $started -ge $StartedUtcTicks + [TimeSpan]::TicksPerSecond
        }
        return $started -ne $StartedUtcTicks
    } catch { return $false }
    finally { $process.Dispose() }
}

function Test-GodevilutionTempOrphan([IO.DirectoryInfo]$Directory) {
    $owner = Join-Path $Directory.FullName 'owner.pid'
    if ([IO.File]::Exists($owner)) {
        foreach ($file in $Directory.EnumerateFiles('owner*.pid')) {
            if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                $file.Length -gt 64 -or [IO.File]::ReadAllText($file.FullName) -notmatch '^([0-9]{1,10}) ([0-9]{1,19})\s*$') {
                return $false
            }
            $id = 0; $ticks = 0L
            if (-not [int]::TryParse($Matches[1], [ref]$id) -or -not [long]::TryParse($Matches[2], [ref]$ticks) -or
                -not (Test-GodevilutionOwnerGone $id $ticks)) { return $false }
        }
        return $true
    }

    # Keep recent legacy launches that could still be between child processes.
    if ($Directory.LastWriteTimeUtc -gt [DateTime]::UtcNow.AddHours(-2)) { return $false }
    if ($Directory.Name -cmatch '^Godevilution-Godot-[a-f0-9]{32}$') {
        $processes = [IO.DirectoryInfo]::new((Join-Path $Directory.FullName 'processes'))
        if (-not $processes.Exists -or ($processes.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { return $false }
        $records = @($processes.EnumerateFiles('*.json') | Where-Object Name -Match '^(engine-version|import|client-[1-4]|server-before-cleanup)\.json$')
        if ($records.Count -eq 0) { return $false }
        foreach ($file in $records) {
            if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or $file.Length -gt 5MB) { return $false }
            try {
                $record = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json
                if (-not $record.StartedUtc -or -not (Test-GodevilutionOwnerGone ([int]$record.ProcessId) ([datetimeoffset]$record.StartedUtc).UtcDateTime.Ticks)) { return $false }
            } catch { return $false }
        }
        return $true
    }
    if ($Directory.Name -cmatch '^Godevilution-.+-[a-f0-9]{32}-command-logs$') {
        $runs = @($Directory.EnumerateFileSystemInfos())
        if ($runs.Count -eq 0) { return $false }
        foreach ($run in $runs) {
            if ($run -isnot [IO.DirectoryInfo] -or ($run.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                $run.Name -notmatch '^(\d{8}-\d{6})-(\d{1,10})$') { return $false }
            $time = [DateTime]::MinValue; $id = 0
            if (-not [DateTime]::TryParseExact($Matches[1], 'yyyyMMdd-HHmmss', [Globalization.CultureInfo]::InvariantCulture,
                [Globalization.DateTimeStyles]::AssumeUniversal, [ref]$time) -or -not [int]::TryParse($Matches[2], [ref]$id) -or
                -not (Test-GodevilutionOwnerGone $id $time.ToUniversalTime().Ticks -RecordedLater)) { return $false }
        }
        return $true
    }
    return $false
}

function Remove-GodevilutionDirectory([string]$Parent, [string]$Path) {
    $directory = [IO.DirectoryInfo]::new($Path)
    if ($directory.Parent.FullName.TrimEnd([IO.Path]::DirectorySeparatorChar) -ne [IO.DirectoryInfo]::new($Parent).FullName.TrimEnd([IO.Path]::DirectorySeparatorChar) -or
        -not $directory.Name.StartsWith('Godevilution', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove a directory outside its Godevilution temp or log root: $Path"
    }
    if ($directory.Exists) {
        if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Refusing to remove a linked directory: $Path" }
        # Directory.Delete removes child links themselves without traversing their targets.
        [IO.Directory]::Delete($directory.FullName, $true)
    }
}

function Get-GodevilutionEntryBytes([IO.FileSystemInfo]$Entry) {
    if (($Entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { return 0L }
    if ($Entry -is [IO.FileInfo]) { return $Entry.Length }
    $bytes = 0L
    foreach ($child in $Entry.EnumerateFileSystemInfos()) {
        $bytes += Get-GodevilutionEntryBytes $child
    }
    return $bytes
}

function Invoke-GodevilutionTempCheck([string]$TempRoot, [string]$AppData, [long]$LimitBytes = 2GB) {
    $lease = Open-GodevilutionCleanupLock (Join-Path $TempRoot '.godevilution-temp.lock')
    try {
        # Migrate before deleting legacy captures that may hold the player's only settings copy.
        Import-LegacyGodotSettings $AppData $TempRoot
        $bytes = 0L
        $remaining = 0
        $removed = 0
        foreach ($entry in [IO.DirectoryInfo]::new($TempRoot).EnumerateFileSystemInfos('Godevilution*')) {
            try {
                if ($entry -is [IO.DirectoryInfo] -and ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0 -and
                    (Test-GodevilutionTempOrphan $entry)) {
                    try {
                        Remove-GodevilutionDirectory $TempRoot $entry.FullName
                        $removed++
                        continue
                    } catch [IO.IOException], [UnauthorizedAccessException] {
                        Write-Warning "Could not remove stale temp entry $($entry.Name): $($_.Exception.Message)"
                    }
                }
                $bytes += Get-GodevilutionEntryBytes $entry
                $remaining++
            } catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] {
                # A live owner can finish while the sweep examines its entry.
            }
        }
        Write-Host "Godevilution temp at $($TempRoot): $bytes bytes in $remaining entries, removed $removed stale directories."
        if ($bytes -gt $LimitBytes) {
            throw "Godevilution temp usage is $bytes bytes and exceeds the $LimitBytes byte limit in $TempRoot. Close active runs and inspect remaining entries without verified owners."
        }
    } finally { $lease.Dispose() }
}

function Save-GodevilutionLaunchLogs([string]$Stage, [string]$RepositoryRoot) {
    $runName = [IO.Path]::GetFileName($Stage)
    if ($runName -cnotmatch '^Godevilution-Godot-[a-f0-9]{32}$') { throw "Invalid Godot staging directory: $Stage" }
    $local = Join-Path $RepositoryRoot '.local'
    $logs = Join-Path $local 'logs'
    foreach ($path in @($local, $logs)) {
        $directory = [IO.Directory]::CreateDirectory($path)
        if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Launch log path is linked: $path" }
    }
    $lease = Open-GodevilutionCleanupLock (Join-Path $logs '.retention.lock')
    try {
        $destination = Join-Path $logs $runName
        $directory = [IO.Directory]::CreateDirectory($destination)
        if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Launch log path is linked: $destination" }
        foreach ($file in [IO.DirectoryInfo]::new($Stage).EnumerateFiles()) {
            # The existing import receipt is a small structured log.
            if ($file.Name -match '^(godot(-player-[1-4])?\.log|server(-[a-z0-9]+)*\.(stdout|stderr)\.log|import\.log|project-stage\.json)$' -and
                ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0 -and $file.Length -le 5MB) {
                [IO.File]::Copy($file.FullName, (Join-Path $destination $file.Name))
            }
        }
        $evidence = [IO.DirectoryInfo]::new((Join-Path $Stage 'processes'))
        if ($evidence.Exists -and ($evidence.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) {
            foreach ($file in $evidence.EnumerateFiles('*.json')) {
                if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or $file.Length -gt 5MB) { continue }
                [void][IO.Directory]::CreateDirectory((Join-Path $destination 'processes'))
                [IO.File]::Copy($file.FullName, (Join-Path $destination ('processes/' + $file.Name)))
            }
        }
        [IO.Directory]::SetLastWriteTimeUtc($destination, [DateTime]::UtcNow)
        $old = [IO.DirectoryInfo]::new($logs).EnumerateDirectories('Godevilution-Godot-*') |
            Where-Object { $_.Name -cmatch '^Godevilution-Godot-[a-f0-9]{32}$' -and
                ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0 } |
            Sort-Object LastWriteTimeUtc, Name -Descending | Select-Object -Skip 20
        foreach ($run in $old) { Remove-GodevilutionDirectory $logs $run.FullName }
        return $destination
    } finally { $lease.Dispose() }
}

function Complete-GodevilutionLaunchStage([string]$TempRoot, [string]$Stage, [string]$RepositoryRoot) {
    try { Write-Host ('Launch logs: ' + (Save-GodevilutionLaunchLogs $Stage $RepositoryRoot)) }
    finally { Remove-GodevilutionDirectory $TempRoot $Stage }
}
