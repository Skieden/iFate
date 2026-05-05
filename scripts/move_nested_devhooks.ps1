$dev = Join-Path $env:APPDATA 'XIVLauncher\addon\Hooks\dev\iFate'
$inner = Join-Path $dev 'iFate'
$backup = 'C:\xampp\ProjectX\ffxiv-dalamud-plugin\iFate\backups\devhooks_nested_backup_20260415'
if (Test-Path $inner) {
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    Move-Item -Path $inner -Destination $backup -Force
    Write-Output "MOVED_INNER:$inner -> $backup"
} else {
    Write-Output 'NO_INNER_FOUND'
}
