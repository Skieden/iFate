param([string]$PluginRoot = (Join-Path $env:APPDATA 'XIVLauncher\installedPlugins\iFate'))
$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath($PluginRoot)
if (-not (Test-Path -LiteralPath $root -PathType Container)) {
    Write-Output "No normal iFate installation found at $root"
    exit 2
}
$payloads = @(Get-ChildItem -LiteralPath $root -Directory | ForEach-Object {
    $dll = Join-Path $_.FullName 'iFate.dll'
    if (Test-Path -LiteralPath $dll -PathType Leaf) {
        $version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll)
        [pscustomobject]@{ Path = $dll; FileVersion = $version.FileVersion; ProductVersion = $version.ProductVersion }
    }
})
if ($payloads.Count -eq 0) { Write-Output 'No installed iFate payloads found.'; exit 2 }
$payloads | Format-List
Write-Output 'These are installed payloads. Use the CLI status bridge to verify which copy is currently loaded.'
