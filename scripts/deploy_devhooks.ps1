$srcBin = 'C:\xampp\ProjectX\ffxiv-dalamud-plugin\iFate\bin\Debug'
$srcRoot = 'C:\xampp\ProjectX\ffxiv-dalamud-plugin\iFate'
$dst = Join-Path $env:APPDATA 'XIVLauncher\addon\Hooks\dev\iFate'
New-Item -ItemType Directory -Path $dst -Force | Out-Null

if (Test-Path $srcBin) {
    Get-ChildItem -Path $srcBin -File -Recurse | ForEach-Object { Copy-Item -Path $_.FullName -Destination $dst -Force }
}

$repoJson = Join-Path $srcRoot 'iFate.json'
if (Test-Path $repoJson) { Copy-Item -Path $repoJson -Destination $dst -Force }

$zipPath = Join-Path $dst 'latest.zip'
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
$itemsToZip = @()
if (Test-Path $srcBin) { $itemsToZip += (Get-ChildItem -Path $srcBin -File | ForEach-Object { $_.FullName }) }
if (Test-Path $repoJson) { $itemsToZip += $repoJson }
if ($itemsToZip.Count -gt 0) { Compress-Archive -Path $itemsToZip -DestinationPath $zipPath -Force }

Write-Output '--- DEST LIST ---'
Get-ChildItem -Path $dst -File | Select-Object Name,Length,LastWriteTime | ConvertTo-Json -Compress

$pf = Join-Path $dst 'iFate.dll'
if (Test-Path $pf) {
    $fv = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($pf)
    Write-Output ('DEPLOYED_FileVersion:' + $fv.FileVersion)
    Write-Output ('DEPLOYED_ProductVersion:' + $fv.ProductVersion)
} else {
    Write-Output 'NO_DLL_FOUND'
}
