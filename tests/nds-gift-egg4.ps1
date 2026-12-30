# Offline synthetic party test. Compile a console runner without launching the desktop UI.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
$dir = Join-Path $root "build/nds-lab/egg4-$([Guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $dir | Out-Null
$pathBefore = $env:PATH
Push-Location $root
try {
    $files = [regex]::Matches((Get-Content CMakeLists.txt -Raw), 'src\\\\(\w+\.cs)') |
        ForEach-Object { Join-Path "$root/src" $_.Groups[1].Value }
    $runner = Join-Path $dir 'Test.exe'
    & "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /r:System.IO.Compression.dll /target:exe /platform:x64 /main:Pilot "/out:$runner" tests\NdsGiftEgg4.cs $files
    if ($LASTEXITCODE) { throw 'Could not compile the Gen IV egg test' }
    $env:PATH = "$root/dist;$env:PATH"
    & $runner
    if ($LASTEXITCODE) { throw 'Gen IV egg test failed' }
} finally {
    $env:PATH = $pathBefore
    Pop-Location
    foreach ($name in 'Test.exe','fixture.bin') {
        $file = Join-Path $dir $name
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    if (!(Get-ChildItem -LiteralPath $dir -Force)) { Remove-Item -LiteralPath $dir }
}
