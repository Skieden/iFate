param(
    [Parameter(Mandatory = $true)]
    [string]$Repository,

    [Parameter(Mandatory = $true)]
    [string]$CertificatePath,

    [Parameter(Mandatory = $true)]
    [string]$CertificatePassword,

    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [string]$GitHubCliPath
)

$ErrorActionPreference = "Stop"

function Resolve-GitHubCli {
    param([string]$ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (-not (Test-Path $ExplicitPath)) {
            throw "gh.exe not found: $ExplicitPath"
        }

        return (Resolve-Path $ExplicitPath).Path
    }

    $command = Get-Command gh -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    $candidates = @(
        (Join-Path $env:ProgramFiles "GitHub CLI\gh.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "GitHub CLI\gh.exe")
    ) | Where-Object { $_ -and (Test-Path $_) }

    if ($candidates.Count -gt 0) {
        return $candidates[0]
    }

    throw "gh.exe was not found. Install GitHub CLI or pass -GitHubCliPath <path>."
}

if (-not (Test-Path $CertificatePath)) {
    throw "Certificate file not found: $CertificatePath"
}

$gh = Resolve-GitHubCli -ExplicitPath $GitHubCliPath
$certificateBytes = [System.IO.File]::ReadAllBytes((Resolve-Path $CertificatePath).Path)
$certificateBase64 = [Convert]::ToBase64String($certificateBytes)

& $gh secret set WINDOWS_CODESIGN_PFX_BASE64 --repo $Repository --body $certificateBase64
if ($LASTEXITCODE -ne 0) {
    throw "Failed to set WINDOWS_CODESIGN_PFX_BASE64."
}

& $gh secret set WINDOWS_CODESIGN_PASSWORD --repo $Repository --body $CertificatePassword
if ($LASTEXITCODE -ne 0) {
    throw "Failed to set WINDOWS_CODESIGN_PASSWORD."
}

& $gh variable set WINDOWS_CODESIGN_TIMESTAMP_URL --repo $Repository --body $TimestampUrl
if ($LASTEXITCODE -ne 0) {
    throw "Failed to set WINDOWS_CODESIGN_TIMESTAMP_URL."
}

Write-Output "GitHub release signing secrets and timestamp variable configured for $Repository"