param([Parameter(Mandatory=$true)][string]$PackagePath,[Parameter(Mandatory=$true)][string]$IconPath)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$package=[System.IO.Compression.ZipFile]::Open([System.IO.Path]::GetFullPath($PackagePath),[System.IO.Compression.ZipArchiveMode]::Update)
try {
    $old=$package.GetEntry('images/icon.png')
    if($null -ne $old){$old.Delete()}
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($package,[System.IO.Path]::GetFullPath($IconPath),'images/icon.png',[System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
} finally {$package.Dispose()}
