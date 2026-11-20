$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TempHygiene.ps1')

Invoke-GodevilutionTempCheck ([IO.Path]::GetTempPath()) $env:APPDATA
