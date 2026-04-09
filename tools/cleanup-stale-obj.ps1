<#
Delete stale obj directories under the repository root to avoid duplicate TargetFramework attributes.
Usage: Run from repo root: .\tools\cleanup-stale-obj.ps1
#>
param(
    [string]$Root = "$(Get-Location)"
)

Write-Host "Cleaning obj directories under $Root"
Get-ChildItem -Path $Root -Recurse -Directory -Filter obj -ErrorAction SilentlyContinue | ForEach-Object {
    try {
        Write-Host "Removing: $($_.FullName)"
        Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction Stop
    } catch {
        Write-Warning "Failed to remove $($_.FullName): $_"
    }
}
Write-Host "Done."
