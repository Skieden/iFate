<#
Run a basic static audit: build with warnings, run a few pattern checks, and write findings to artifacts/static-audit.txt
Usage: from repo root: .\tools\run-static-audit.ps1
#>
param(
    [string]$Root = "$(Get-Location)",
    [string]$Out = "artifacts/static-audit.txt"
)

Set-Location -Path $Root
Remove-Item -Path $Out -ErrorAction SilentlyContinue -Force
New-Item -ItemType File -Path $Out -Force | Out-Null

Write-Host "Running dotnet build (warnings allowed)"
dotnet build "$Root\iFate.sln" -c Release 2>&1 | Tee-Object -FilePath $Out

Add-Content -Path $Out -Value "`n-- Quick grep findings --`n"

# Patterns to look for (examples)
$patterns = @(
    'TODO:',
    'FIXME',
    'Unsafe',
    'Thread\.Start\(',
    '\.Result',
    'Task\.Wait\('
)

foreach ($p in $patterns) {
    Add-Content -Path $Out -Value "Matches for pattern: $p"
    Get-ChildItem -Path $Root -Recurse -Include *.cs -ErrorAction SilentlyContinue | Select-String -Pattern $p | ForEach-Object {
        Add-Content -Path $Out -Value "$_"
    }
}

Write-Host "Static audit written to $Out"
