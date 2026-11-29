Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$testsPath = Join-Path $repoRoot "Tests"

if (-not (Test-Path -LiteralPath $testsPath)) {
    Write-Error "Tests directory not found: $testsPath"
}

$allowedSkipMarker = "Integration test requires Dalamud runtime assembly resolution inside test host."
$allowedRuntimeCoupledFiles = @(
    (Join-Path $testsPath "MainWindowStartupTests.cs"),
    # Config migration tests deliberately provide a host-interface proxy; no game memory is used.
    (Join-Path $testsPath "ConfigurationAuditTests.cs"),
    (Join-Path $testsPath "IpcIntegration\RuntimeIntegrationTests.cs"),
    (Join-Path $testsPath "IpcMocks\LocalIpcInterfaces.cs"),
    (Join-Path $testsPath "IpcMocks\MovementIpcAdditionalTests.cs"),
    (Join-Path $testsPath "IpcMocks\WrathComboIpcClientTests.cs")
)

$violations = New-Object System.Collections.Generic.List[string]

Get-ChildItem -LiteralPath $testsPath -Recurse -File -Filter *.cs | ForEach-Object {
    $path = $_.FullName
    $content = Get-Content -LiteralPath $path -Raw

    if ($allowedRuntimeCoupledFiles -contains $path) {
        return
    }

    # Check namespace references, not labels such as the persisted "Dalamud live chat" detection source.
    if ($content -match '\bDalamud\s*\.') {
        $violations.Add("Runtime-coupled Dalamud reference found in test file: $path")
    }
}

if ($violations.Count -gt 0) {
    Write-Host "Runtime test-coupling check failed:" -ForegroundColor Red
    $violations | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
    exit 1
}

Write-Host "Runtime test-coupling check passed." -ForegroundColor Green
