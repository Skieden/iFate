param(
    [Parameter(Mandatory = $true)][string] $PackagePath,
    [Parameter(Mandatory = $true)][string] $ExpectedVersion
)
$ErrorActionPreference = 'Stop'
$zip = [IO.Compression.ZipFile]::OpenRead([IO.Path]::GetFullPath($PackagePath))
try {
    $entry = $zip.GetEntry('iFate.json')
    if ($null -eq $entry) { throw 'Embedded package has no iFate.json manifest.' }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    if ($manifest.InternalName -ne 'iFate' -or [version]$manifest.AssemblyVersion -ne [version]$ExpectedVersion) {
        throw "Installer requires iFate $ExpectedVersion, but embedded package is $($manifest.InternalName) $($manifest.AssemblyVersion). Build the matching plugin first."
    }
    Write-Output "Embedded installer package version verified: $ExpectedVersion"
}
finally { $zip.Dispose() }
