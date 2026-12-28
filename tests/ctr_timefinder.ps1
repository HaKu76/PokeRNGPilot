$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$files=[regex]::Matches((Get-Content CMakeLists.txt -Raw),'src\\\\\w+\.cs') | ForEach-Object { $_.Value.Replace('\\','\') }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /reference:System.IO.Compression.dll /main:TimeFinderTest /out:work\test-timefinder.exe $files tests\ctr_timefinder.cs
if($LASTEXITCODE){throw "Compile failed"}
& .\work\test-timefinder.exe
if($LASTEXITCODE){throw "Tests failed"}
