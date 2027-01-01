$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$files=[regex]::Matches((Get-Content CMakeLists.txt -Raw),'src\\\\\w+\.cs') | ForEach-Object { $_.Value.Replace('\\','\') }
if ($files -notcontains 'src\CtrAutomationRpc.cs') { $files+='src\CtrAutomationRpc.cs' }
[void][System.IO.Directory]::CreateDirectory((Join-Path $PWD 'build'))
$out=Join-Path $PWD ("build\ctr-rpc-"+[guid]::NewGuid().ToString("N")+".exe")
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /reference:System.IO.Compression.dll /main:CtrRpcTest "/out:$out" $files tests\ctr_rpc.cs
    if ($LASTEXITCODE) { throw 'Compile failed' }
    & $out $PID
    if ($LASTEXITCODE) { throw 'RPC tests failed' }
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out }
}
