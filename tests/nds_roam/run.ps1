# Run from the project root on Windows. The harness works on an isolated save copy.
param(
 [ValidatePattern('^IR[AB][JODFIS]$')][string]$Code='IRAJ',
 [ValidateRange(0,59)][int]$Second=26,
 [ValidateRange(1,100000)][int]$Goal=1143,
 [ValidateRange(1,40)][int]$Attempts=10,
 [int]$ExpectMiss=-1,
 [int]$ExpectNext=-1,
 [int]$AutoNext=-1,
 [switch]$ExpectResume,
 [switch]$NonShiny,
 [ValidateSet('door','final')][string]$Start='door',
 [string]$Emulator='dist/melonDS/melonDS.exe',
 [switch]$Shiny,
 [switch]$StopFirst,
 [switch]$Replay,
 [switch]$Planned,
 [string]$Calibration,
 [ValidateRange(0,1200)][int]$DoorTicks=0,
 [string]$Clock,
 [string]$Mac='0009bf112233'
)
$ErrorActionPreference='Stop'
if($Shiny -and $NonShiny){throw 'Choose one shiny filter'}
if ($Clock -and $PSBoundParameters.ContainsKey('Second')) {throw 'Choose -Clock or -Second'}
$timeArgs=if ($Clock) { '--clock',$Clock } else { '--second',[string]$Second }
$project=(Resolve-Path .).Path
$lab=Join-Path $project 'build/nds-lab/black-roam'
New-Item -ItemType Directory -Path $lab -Force | Out-Null
$driver=Join-Path $lab ("Driver-{0}.exe" -f [Guid]::NewGuid().ToString('N'))
$files=[regex]::Matches((Get-Content CMakeLists.txt -Raw),'src\\\\(\w+\.cs)') |
 ForEach-Object {Join-Path "$project/src" $_.Groups[1].Value}
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /r:System.IO.Compression.dll /target:exe /platform:x64 /optimize+ '/define:NDS_LAB,NDS_ROAM_TEST' /main:Pilot "/out:$driver" tests\nds_roam\Driver.cs $files
if($LASTEXITCODE){throw 'Cannot build the test driver'}
$oldPath=$env:PATH
$oldGoals=$env:TEST_GOALS
$oldShiny=$env:TEST_SHINY
$oldStop=$env:TEST_STOP
$oldMiss=$env:TEST_MISS
$oldNext=$env:TEST_NEXT
$oldAuto=$env:TEST_AUTO
$oldResume=$env:TEST_RESUME
$oldReplay=$env:TEST_REPLAY
try{
 $env:TEST_REPLAY=[string][int]$Replay.IsPresent
 $env:PATH="$project/dist;$env:PATH"
 $env:TEST_GOALS="$Goal/$Attempts"
 $env:TEST_MISS=if($ExpectMiss -ge 0){[string]$ExpectMiss}else{$null}
 $env:TEST_NEXT=if($ExpectNext -ge 0){[string]$ExpectNext}else{$null}
 $env:TEST_AUTO=if($AutoNext -ge 0){[string]$AutoNext}else{$null}
 $env:TEST_RESUME=[string][int]$ExpectResume.IsPresent
 $env:TEST_SHINY=if($NonShiny){'4'}else{[string][int]$Shiny.IsPresent}
 $env:TEST_STOP=[string][int]$StopFirst.IsPresent
 $planArgs=@(if($Planned){'--planned'})
 if($DoorTicks){$planArgs+=@('--door-ticks',$DoorTicks)}
 if($Calibration){$planArgs+=@('--calibration',$Calibration)}
 python -B tests/nds_roam/route.py --code $Code @timeArgs @planArgs --mac $Mac --handoff $Start --driver $driver --emulator $Emulator --timeout 600
 if($LASTEXITCODE){throw 'See driver.log in the evidence directory'}
}finally{
 $env:PATH=$oldPath
 $env:TEST_GOALS=$oldGoals
 $env:TEST_SHINY=$oldShiny
 $env:TEST_STOP=$oldStop
 $env:TEST_MISS=$oldMiss
 $env:TEST_NEXT=$oldNext
 $env:TEST_AUTO=$oldAuto
 $env:TEST_RESUME=$oldResume
 $env:TEST_REPLAY=$oldReplay
 if(Test-Path -LiteralPath $driver){Remove-Item -LiteralPath $driver}
}
