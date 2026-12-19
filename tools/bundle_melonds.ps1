param([string]$Archive = "$PSScriptRoot/../work/melonDS-1.1-windows-x86_64.zip")
$ErrorActionPreference = 'Stop'
$expected = '9F3F8A244103BE20B5B657AF5B0ED1B2A66BB20A7181476A6D294C9A53D4F8C8'
if (!(Test-Path -LiteralPath $Archive -PathType Leaf)) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Archive) | Out-Null
    Invoke-WebRequest -Uri 'https://github.com/melonDS-emu/melonDS/releases/download/1.1/melonDS-1.1-windows-x86_64.zip' -OutFile $Archive
}
if ((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $expected) {
    throw 'Unexpected melonDS 1.1 archive. Check the release checksum.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dir = New-Item -ItemType Directory -Force -Path "$PSScriptRoot/../dist/melonDS"
$zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    $entry = $zip.GetEntry('melonDS.exe')
    if (!$entry) { throw 'Missing melonDS.exe' }
    [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $dir.FullName 'melonDS.exe'), $true)
} finally {
    $zip.Dispose()
}
