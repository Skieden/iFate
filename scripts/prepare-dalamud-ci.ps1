param([string] $Destination = (Join-Path $env:RUNNER_TEMP 'ifate-dalamud'))
$ErrorActionPreference = 'Stop'
# Official SamplePlugin CI uses this distribution; keep host DLLs outside source/output.
$archive = "$Destination.zip"
Invoke-WebRequest -Uri 'https://goatcorp.github.io/dalamud-distrib/latest.zip' -OutFile $archive
Expand-Archive -LiteralPath $archive -DestinationPath $Destination -Force
foreach ($required in @('Dalamud.dll', 'FFXIVClientStructs.dll', 'Lumina.dll', 'Lumina.Excel.dll')) {
    if (!(Test-Path -LiteralPath (Join-Path $Destination $required))) { throw "Missing Dalamud dependency: $required" }
}
if (!$env:GITHUB_ENV) { throw 'This helper is intended for GitHub Actions.' }
"DALAMUD_HOME=$Destination" | Out-File -LiteralPath $env:GITHUB_ENV -Encoding utf8 -Append
Get-FileHash -LiteralPath $archive -Algorithm SHA256 | Format-List
