$dll = Join-Path $env:APPDATA "XIVLauncher\addon\Hooks\dev\iFate\iFate.dll"
if (Test-Path $dll) {
  $fv = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll)
  Write-Output "Path:$dll"
  Write-Output "FileVersion:$($fv.FileVersion)"
  Write-Output "ProductVersion:$($fv.ProductVersion)"
} else {
  Write-Output "MISSING"
  exit 2
}