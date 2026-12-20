param([string]$Ucrt = 'C:\msys64\ucrt64')
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
$Ucrt = (Resolve-Path $Ucrt).Path
$cmake = (Get-Command cmake.exe).Source
$python = (Get-Command python.exe).Source
$oldPath = $env:PATH
$oldPkg = $env:PKG_CONFIG_PATH
try {
$env:PATH = "$Ucrt\bin;$env:SystemRoot\System32;$env:SystemRoot"
$env:PKG_CONFIG_PATH = "$Ucrt\lib\pkgconfig"
& $python tools/patch_melonds.py
if ($LASTEXITCODE) { throw 'melonDS patch failed' }
& $cmake -G Ninja -S work/ds-menu/melonDS-1.1 -B work/ds-build "-DCMAKE_PREFIX_PATH=$Ucrt" -DCMAKE_BUILD_TYPE=Release -DENABLE_JIT=ON -DENABLE_LTO_RELEASE=OFF -DENABLE_GDBSTUB=OFF "-DCMAKE_POLICY_VERSION_MINIMUM=3.5"
if ($LASTEXITCODE) { throw 'melonDS configure failed' }
& $cmake --build work/ds-build --target melonDS --parallel 6
if ($LASTEXITCODE) { throw 'melonDS build failed' }
$out = New-Item -Type Directory -Force dist/melonDS
$seen = @{}
function Copy-MelonBinary($file, $folder) {
    $name = Split-Path $file -Leaf
    if ($seen[$name]) { return }
    $seen[$name] = $true
    Copy-Item -LiteralPath $file -Destination $folder -Force
    $imports = & objdump.exe -p $file | Select-String 'DLL Name:\s*(\S+)'
    if ($LASTEXITCODE) { throw "Cannot inspect $file" }
    foreach ($import in $imports) {
        $lib = Join-Path "$Ucrt/bin" $import.Matches[0].Groups[1].Value
        if (Test-Path -LiteralPath $lib) { Copy-MelonBinary $lib $out.FullName }
        elseif ($import.Matches[0].Groups[1].Value -match '^(lib|Qt6|SDL)') { throw "Missing dependency $lib" }
    }
}
Copy-MelonBinary work/ds-build/melonDS.exe $out.FullName
Copy-MelonBinary "$Ucrt/bin/SDL3.dll" $out.FullName
$plugins = (Get-ChildItem $Ucrt -Recurse -Filter qwindows.dll | Select-Object -First 1).Directory.Parent.FullName
foreach ($group in 'platforms','imageformats','styles','multimedia','audio','tls','iconengines') {
    if (!(Test-Path "$plugins/$group")) { continue }
    $dest = New-Item -Type Directory -Force "$out/$group"
    foreach ($file in Get-ChildItem "$plugins/$group/*.dll") {
        if ($group -eq 'platforms' -and $file.Name -ne 'qwindows.dll') { continue }
        Copy-MelonBinary $file.FullName $dest.FullName
    }
}
if (!(Test-Path "$out/platforms/qwindows.dll")) { throw 'Qt Windows plugin missing' }
} finally {
    $env:PATH = $oldPath
    $env:PKG_CONFIG_PATH = $oldPkg
}
