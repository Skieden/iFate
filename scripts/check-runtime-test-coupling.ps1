Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$testsPath = Join-Path $repoRoot "Tests"

if (-not (Test-Path -LiteralPath $testsPath)) {
    Write-Error "Tests directory not found: $testsPath"
}

$allowedDalamudReferenceFile = Join-Path $testsPath "DpapiAndQueueTests.cs"
$allowedSkipMarker = "Integration test requires Dalamud runtime assembly resolution inside test host."
$allowedRuntimeCoupledFiles = @(
    (Join-Path $testsPath "DpapiAndQueueTests.cs"),
    (Join-Path $testsPath "MainWindowStartupTests.cs"),
    (Join-Path $testsPath "IpcIntegration\RuntimeIntegrationTests.cs"),
    (Join-Path $testsPath "IpcMocks\LocalIpcInterfaces.cs"),
    (Join-Path $testsPath "IpcMocks\MovementIpcAdditionalTests.cs"),
    (Join-Path $testsPath "IpcMocks\WrathComboIpcClientTests.cs")
)

$violations = New-Object System.Collections.Generic.List[string]

Get-ChildItem -LiteralPath $testsPath -Recurse -File -Filter *.cs | ForEach-Object {
    $path = $_.FullName
    $content = Get-Content -LiteralPath $path -Raw

    if ($path -ieq $allowedDalamudReferenceFile) {
        if ($content -notmatch [regex]::Escape($allowedSkipMarker)) {
            $violations.Add("Allowed integration test file is missing required skip marker: $path")
        }

        return
    }

    if ($allowedRuntimeCoupledFiles -contains $path) {
        return
    }

    if ($content -match "Dalamud") {
        $violations.Add("Runtime-coupled Dalamud reference found in test file: $path")
    }
}

if ($violations.Count -gt 0) {
    Write-Host "Runtime test-coupling check failed:" -ForegroundColor Red
    $violations | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
    exit 1
}

Write-Host "Runtime test-coupling check passed." -ForegroundColor Green
