param(
    [switch]$Remove,
    [string]$OutputDir = "artifacts/archive"
)

Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$source = Join-Path $repoRoot 'gbr_decompiled'

if (-not (Test-Path $source)) {
    Write-Error "Source folder not found: $source"
    exit 2
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$time = Get-Date -Format 'yyyyMMdd-HHmmss'
$zipName = "gbr_decompiled-$time.zip"
$zipPath = Join-Path $OutputDir $zipName

Write-Host "Creating archive: $zipPath"

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($source, $zipPath)

if ($Remove) {
    Write-Host "Removing original directory: $source"
    Remove-Item -Recurse -Force $source
}

Write-Host "Archive completed: $zipPath"
exit 0
