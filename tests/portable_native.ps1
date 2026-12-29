param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
# Load the bundled CRT explicitly so an installed redistributable cannot mask missing files.
foreach ($name in 'vcruntime140.dll','vcruntime140_1.dll','msvcp140.dll','pilot_pf3.dll','pilot_desktop.dll') {
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    $handle = [System.Runtime.InteropServices.NativeLibrary]::Load($file.FullName)
    if ($name -eq 'pilot_desktop.dll') {
        foreach ($entry in 'dsLuaOpen','dsLuaSample','dsLuaClose') {
            [void][System.Runtime.InteropServices.NativeLibrary]::GetExport($handle, $entry)
        }
    }
    Write-Output "Loaded $name"
}
