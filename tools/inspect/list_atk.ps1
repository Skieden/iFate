$path = 'C:\Users\kama7\AppData\Roaming\xivlauncher\Addon\Hooks\dev\FFXIVClientStructs.dll'
if (-not (Test-Path $path)) {
    Write-Output "File not found: $path"
    exit 2
}
try {
    $asm = [System.Reflection.Assembly]::LoadFrom($path)
    $asm.GetTypes() | Where-Object { $_.FullName -like '*Atk*' -or $_.Name -like '*Atk*' } | Sort-Object FullName | ForEach-Object { Write-Output $_.FullName }
} catch {
    $e = $_.Exception
    Write-Output "Load failed: $($e.Message)"
    $rtle = $null
    if ($e -is [System.Reflection.ReflectionTypeLoadException]) { $rtle = $e }
    elseif ($e.InnerException -is [System.Reflection.ReflectionTypeLoadException]) { $rtle = $e.InnerException }
    if ($rtle -ne $null) {
        foreach ($le in $rtle.LoaderExceptions) { Write-Output "LoaderException: $($le.Message)" }
    } else {
        Write-Output $e.ToString()
    }
    exit 3
}
