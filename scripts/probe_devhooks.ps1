$dev = Join-Path $env:APPDATA 'XIVLauncher\addon\Hooks\dev\iFate'
Write-Output '---DEV HOOKS FILES (top-level)---'
if (Test-Path $dev) { Get-ChildItem -Path $dev -File | Select-Object Name,Length,LastWriteTime | Format-List } else { Write-Output 'DEV_NOT_FOUND' }

Write-Output '---DEV HOOKS FILES (recursive)---'
if (Test-Path $dev) { Get-ChildItem -Path $dev -Recurse -File | Select-Object FullName,Name,Length,LastWriteTime | Format-List } else { Write-Output 'DEV_NOT_FOUND' }

Write-Output '---I FATE JSON (top-level)---'
$jf = Join-Path $dev 'iFate.json'
if (Test-Path $jf) { Get-Content $jf -Raw } else { Write-Output 'NO_JSON' }

Write-Output '---LATEST.ZIP ENTRIES---'
$zip = Join-Path $dev 'latest.zip'
if (Test-Path $zip) { Add-Type -AssemblyName System.IO.Compression.FileSystem; [System.IO.Compression.ZipFile]::OpenRead($zip).Entries | Select FullName,CompressedLength,Length | Format-Table -AutoSize } else { Write-Output 'NO_ZIP' }

Write-Output '---LOOK FOR NESTED PAYLOADS (.zip inside folder)---'
if (Test-Path $dev) { Get-ChildItem -Path $dev -Recurse -Filter '*.zip' | Select-Object FullName,Length,LastWriteTime | Format-List } else { Write-Output 'DEV_NOT_FOUND' }

Write-Output '---RECENT ACTIVITY JOURNAL ERRORS (tail 400)---'
$aj = Join-Path $env:APPDATA 'XIVLauncher\pluginConfigs\iFate\activity-journal.jsonl'
if (Test-Path $aj) {
    Get-Content $aj -Tail 400 -Encoding UTF8 | Select-String -Pattern 'exception|error|failed|could not|load|unhandled|iFate.dll|iFate.json|Plugin' -CaseSensitive:$false -AllMatches | ForEach-Object { $_.Line }
} else { Write-Output 'NO_ACTIVITY_JOURNAL' }

Write-Output '---CHECK DEV HOOKS PERMISSIONS---'
if (Test-Path $dev) { Get-Acl $dev | Format-List } else { Write-Output 'DEV_NOT_FOUND' }

Write-Output '---END PROBE---'