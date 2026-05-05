$dir = 'C:\Users\kama7\AppData\Roaming\xivlauncher\Addon\Hooks\dev'
$pattern = 'AtkValueType'
if(-not (Test-Path $dir)) { Write-Output "Hooks dev path not found: $dir"; exit 2 }
Get-ChildItem -Path $dir -Filter *.dll -File -Recurse | ForEach-Object {
    $p = $_.FullName
    try {
        $b = [System.IO.File]::ReadAllBytes($p)
        $s = [System.Text.Encoding]::ASCII.GetString($b)
        if ($s.Contains($pattern)) { Write-Output "FOUND in: $p" }
    } catch { }
}
