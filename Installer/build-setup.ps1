param(
    [string]$Configuration = "Release",
    [string]$RuntimeIdentifier = "win-x64",
    [string]$CompilerPath,
    [string]$SignToolPath,
    [string]$CertificatePath,
    [string]$CertificatePassword,
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"

function Resolve-InnoCompiler {
    param([string]$ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (-not (Test-Path $ExplicitPath)) {
            throw "Inno Setup compiler not found: $ExplicitPath"
        }

        return (Resolve-Path $ExplicitPath).Path
    }

    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
    ) | Where-Object { $_ -and (Test-Path $_) }

    if ($candidates.Count -gt 0) {
        return $candidates[0]
    }

    $command = Get-Command iscc -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    throw "Inno Setup Compiler (ISCC.exe) was not found. Install Inno Setup 6 or pass -CompilerPath <path>."
}

function Resolve-SignTool {
    param([string]$ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (-not (Test-Path $ExplicitPath)) {
            throw "signtool.exe not found: $ExplicitPath"
        }

        return (Resolve-Path $ExplicitPath).Path
    }

    $command = Get-Command signtool -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    $candidateRoots = @(
        (Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"),
        (Join-Path $env:ProgramFiles "Windows Kits\10\bin")
    ) | Where-Object { $_ -and (Test-Path $_) }

    foreach ($root in $candidateRoots) {
        $candidate = Get-ChildItem $root -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1

        if ($null -ne $candidate) {
            return $candidate.FullName
        }
    }

    throw "signtool.exe was not found. Install the Windows SDK or pass -SignToolPath <path>."
}

function Get-InstallerVersion {
    param([string]$ProjectPath)

    [xml]$projectXml = Get-Content $ProjectPath -Raw
    $version = @(
        $projectXml.Project.PropertyGroup |
            ForEach-Object { $_.Version } |
            Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
    )[0]

    if ([string]::IsNullOrWhiteSpace($version)) {
        throw "Could not determine installer version from $ProjectPath"
    }

    return $version.Trim()
}

function ConvertTo-VersionInfo {
    param([string]$Version)

    if ([string]::IsNullOrWhiteSpace($Version)) {
        throw "Version is required."
    }

    $numeric = ($Version -split '-', 2)[0].Trim()
    if ([string]::IsNullOrWhiteSpace($numeric)) {
        throw "Could not derive numeric version info from '$Version'"
    }

    $parts = $numeric.Split('.') | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
    if ($parts.Count -gt 4) {
        throw "Too many numeric version segments in '$Version'"
    }

    foreach ($part in $parts) {
        if ($part -notmatch '^\d+$') {
            throw "Non-numeric version segment '$part' in '$Version'"
        }
    }

    while ($parts.Count -lt 4) {
        $parts += '0'
    }

    return ($parts -join '.')
}

function Sign-File {
    param(
        [string]$FilePath,
        [string]$CertificateFile,
        [string]$Password,
        [string]$TimeStampServer,
        [string]$ToolPath
    )

    if ([string]::IsNullOrWhiteSpace($CertificateFile)) {
        return
    }

    if (-not (Test-Path $FilePath)) {
        throw "Cannot sign missing file: $FilePath"
    }

    if (-not (Test-Path $CertificateFile)) {
        throw "Certificate file not found: $CertificateFile"
    }

    $signTool = Resolve-SignTool -ExplicitPath $ToolPath
    $arguments = @(
        'sign',
        '/fd', 'SHA256',
        '/td', 'SHA256',
        '/f', $CertificateFile
    )

    if (-not [string]::IsNullOrWhiteSpace($Password)) {
        $arguments += @('/p', $Password)
    }

    if (-not [string]::IsNullOrWhiteSpace($TimeStampServer)) {
        $arguments += @('/tr', $TimeStampServer)
    }

    $arguments += $FilePath

    & $signTool @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "signtool.exe failed while signing $FilePath"
    }
}

$installerProject = Join-Path $PSScriptRoot "iFate.Installer.csproj"
$setupScript = Join-Path $PSScriptRoot "iFate.Setup.iss"
$publishDir = Join-Path $PSScriptRoot "bin\$Configuration\net10.0-windows\$RuntimeIdentifier\publish"
$installerExe = Join-Path $publishDir "iFate.Installer.exe"
$outputDir = Join-Path $PSScriptRoot "dist"

if (-not $SkipPublish) {
    & dotnet publish $installerProject -c $Configuration -r $RuntimeIdentifier
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed."
    }
}

if (-not (Test-Path $installerExe)) {
    throw "Published installer not found: $installerExe"
}

Sign-File -FilePath $installerExe -CertificateFile $CertificatePath -Password $CertificatePassword -TimeStampServer $TimestampUrl -ToolPath $SignToolPath

$compiler = Resolve-InnoCompiler -ExplicitPath $CompilerPath
$version = Get-InstallerVersion -ProjectPath $installerProject
$versionInfo = ConvertTo-VersionInfo -Version $version

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null

$compilerArgs = @(
    "/DMyAppVersion=$version",
    "/DMyAppVersionInfo=$versionInfo",
    "/DInstallerExePath=$installerExe",
    "/DOutputDir=$outputDir",
    $setupScript
)

& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe failed."
}

$setupExe = Join-Path $outputDir "iFate-Setup-$version.exe"
if (-not (Test-Path $setupExe)) {
    $latestSetup = Get-ChildItem $outputDir -Filter "iFate-Setup-*.exe" |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($null -ne $latestSetup) {
        $setupExe = $latestSetup.FullName
    }
}

Sign-File -FilePath $setupExe -CertificateFile $CertificatePath -Password $CertificatePassword -TimeStampServer $TimestampUrl -ToolPath $SignToolPath

Write-Output "Setup created: $setupExe"