param(
    [string] $OutputDir = (Join-Path $PSScriptRoot '..\bin\x64\Release'),
    [string] $ExpectedVersion = ''
)

$ErrorActionPreference = 'Stop'

$pluginName = 'iFate'
$resolvedOutputDir = [System.IO.Path]::GetFullPath($OutputDir)

if (-not (Test-Path -LiteralPath $resolvedOutputDir -PathType Container)) {
    throw "Plugin output directory does not exist: $resolvedOutputDir"
}

$requiredFiles = @(
    "$pluginName.dll",
    "$pluginName.deps.json",
    "$pluginName.json",
    "$pluginName.Core.dll",
    "$pluginName.Runtime.dll",
    "images\icon.png"
)

foreach ($fileName in $requiredFiles) {
    $path = Join-Path $resolvedOutputDir $fileName
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required package file is missing: $path"
    }

    if ((Get-Item -LiteralPath $path).Length -le 0) {
        throw "Required package file is empty: $path"
    }
}

$manifestPath = Join-Path $resolvedOutputDir "$pluginName.json"
$manifest = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace($ExpectedVersion)) {
    $ExpectedVersion = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\iFate.json') | ConvertFrom-Json).AssemblyVersion
}
if ([version]$manifest.AssemblyVersion -ne [version]$ExpectedVersion) {
    throw "Output manifest version $($manifest.AssemblyVersion) does not match expected $ExpectedVersion."
}
$dllVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $resolvedOutputDir 'iFate.dll')).Version
if ($dllVersion -ne [version]$ExpectedVersion) { throw "Output DLL version $dllVersion does not match expected $ExpectedVersion." }
if ($manifest.InternalName -ne $pluginName) {
    throw "Manifest InternalName was '$($manifest.InternalName)', expected '$pluginName'."
}

if ($manifest.Name -ne $pluginName) {
    throw "Manifest Name was '$($manifest.Name)', expected '$pluginName'."
}

if ($manifest.DalamudApiLevel -ne 15) {
    throw "Manifest DalamudApiLevel was '$($manifest.DalamudApiLevel)', expected '15'."
}

$zipPath = Join-Path $resolvedOutputDir "$pluginName\latest.zip"
if (-not (Test-Path -LiteralPath $zipPath -PathType Leaf)) {
    throw "Dalamud package zip is missing: $zipPath"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    $entries = @($zip.Entries | ForEach-Object { $_.FullName.Replace('/', '\') })
    foreach ($fileName in $requiredFiles) {
        if ($entries -notcontains $fileName) {
            throw "Package zip is missing required entry: $fileName"
        }
        $entry = $zip.Entries | Where-Object { $_.FullName.Replace('/', '\') -eq $fileName } | Select-Object -First 1
        $entryStream = $entry.Open()
        try { $packageHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($entryStream)) }
        finally { $entryStream.Dispose() }
        if ($packageHash -ne (Get-FileHash -LiteralPath (Join-Path $resolvedOutputDir $fileName) -Algorithm SHA256).Hash) {
            throw "Package entry differs from the current build output: $fileName"
        }
    }

    $forbiddenPatterns = @(
        '*\.git\*',
        'bin\*',
        'obj\*',
        'Tests\*',
        'Tests.Core\*',
        'AnimusBooks\*',
        'AetherAttuner\*',
        'CrafterGathererArmoury\*',
        'SideQuestor\*',
        '*.cs',
        '*.csproj',
        '*.sln'
    )

    foreach ($entry in $entries) {
        foreach ($pattern in $forbiddenPatterns) {
            if ($entry -like $pattern) {
                throw "Package zip contains forbidden entry '$entry' matching '$pattern'."
            }
        }
    }
}
finally {
    $zip.Dispose()
}

Write-Host "Plugin package smoke check passed for $resolvedOutputDir"
