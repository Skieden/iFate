$p = 'C:\Users\kama7\AppData\Roaming\xivlauncher\Addon\Hooks\dev\FFXIVClientStructs.dll'
if (-not (Test-Path $p)) { Write-Output "File not found: $p"; exit 2 }
$b = [System.IO.File]::ReadAllBytes($p)
$s = [System.Text.Encoding]::ASCII.GetString($b)
if ($s.Contains('AtkValueType')) {
    $idx = $s.IndexOf('AtkValueType')
    $start = [Math]::Max(0,$idx-60)
    $len = [Math]::Min(120,$s.Length - $start)
    Write-Output "Found context:"
    Write-Output $s.Substring($start,$len)
} else {
    Write-Output "NOTFOUND"
}
