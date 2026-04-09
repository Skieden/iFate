param(
    [string]$Remote = "origin",
    [string]$GitPath,
    [switch]$Push
)

$ErrorActionPreference = "Stop"

function Resolve-Git {
    param([string]$ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (-not (Test-Path $ExplicitPath)) {
            throw "git.exe not found: $ExplicitPath"
        }

        return (Resolve-Path $ExplicitPath).Path
    }

    $command = Get-Command git -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    $candidates = @(
        (Join-Path $env:ProgramFiles "Git\cmd\git.exe"),
        (Join-Path $env:ProgramFiles "Git\bin\git.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Git\cmd\git.exe")
    ) | Where-Object { $_ -and (Test-Path $_) }

    if ($candidates.Count -gt 0) {
        return $candidates[0]
    }

    throw "git.exe was not found. Install Git for Windows or pass -GitPath <path>."
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "iFate.csproj"
$changelogPath = Join-Path $repoRoot "CHANGELOG.md"

if (-not (Test-Path $projectPath)) {
    throw "Project file not found: $projectPath"
}

if (-not (Test-Path $changelogPath)) {
    throw "Changelog file not found: $changelogPath"
}

[xml]$projectXml = Get-Content $projectPath -Raw
$version = @(
    $projectXml.Project.PropertyGroup |
        ForEach-Object { $_.Version } |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
)[0]

if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Could not determine project version from $projectPath"
}

$version = $version.Trim()
$tag = "v$version"
$changelog = Get-Content $changelogPath -Raw
$pattern = '(?ms)^## \[' + [regex]::Escape($version) + '\].*?(?=^## \[|\z)'
$match = [regex]::Match($changelog, $pattern)

if (-not $match.Success) {
    throw "No CHANGELOG.md section exists for version $version"
}

$git = Resolve-Git -ExplicitPath $GitPath
Push-Location $repoRoot
try {
    & $git rev-parse --is-inside-work-tree | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "The project directory is not a git repository: $repoRoot"
    }

    $existingTag = & $git tag --list $tag
    if (-not [string]::IsNullOrWhiteSpace(($existingTag | Out-String).Trim())) {
        throw "Tag $tag already exists."
    }

    $message = "iFate $tag"
    & $git tag -a $tag -m $message
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to create tag $tag"
    }

    if ($Push) {
        & $git push $Remote $tag
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to push tag $tag to $Remote"
        }
    }
}
finally {
    Pop-Location
}

if ($Push) {
    Write-Output "Created and pushed $tag"
}
else {
    Write-Output "Created $tag"
}