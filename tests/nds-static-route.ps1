# Run from the repository root after building the patched emulator and the desktop DLLs.
# Each game family uses its own early save with an empty party.
param(
 [ValidatePattern('^(?:APAJ-6|APAE-5|ADAJ-0|ADAE-5|CPU[JE]-0|IP[KG][JEFDSI]-0|IP[KG]E-10)$')][string[]]$Version=@('APAJ-6'),
 [ValidateRange(0,2)][int[]]$Slot=@(0,1,2),
 [ValidateRange(1300,65535)][int]$Delay=1701,
 [ValidateRange(0,1000000)][int]$Advances=0,
 [string]$Fixture,
 [string]$Emulator='work/ds-build/melonDS.exe',
 [ValidatePattern('^Route[A-Za-z0-9]*$')][string]$RunnerName='Route',
 [switch]$BuildOnly,
 [switch]$PrepareOnly,
 [switch]$CheckPanel
)
$ErrorActionPreference='Stop'
if(($PrepareOnly -and $CheckPanel) -or ($BuildOnly -and ($CheckPanel -or $PrepareOnly))){throw 'Choose only one mode'}
if(!$CheckPanel -and !$BuildOnly){
 $emulatorFile=(Resolve-Path -LiteralPath $Emulator).Path
 if(![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($emulatorFile)).Contains('PilotShot: emulator inactive')){
  throw 'Use a patched melonDS build with hidden test window support.'
 }
}
$root=(Resolve-Path .).Path
$lab=Join-Path $root 'build/nds-lab'
New-Item -ItemType Directory -Path $lab -Force | Out-Null
if($CheckPanel){$runnerName='Panel'}
$files=[regex]::Matches((Get-Content CMakeLists.txt -Raw),'src\\\\(\w+\.cs)') | ForEach-Object {Join-Path "$root/src" $_.Groups[1].Value}
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /r:System.IO.Compression.dll /target:winexe /define:NDS_LAB /main:Pilot /platform:x64 "/out:$lab\$runnerName.exe" tests\NdsStaticRoute.cs tests\NdsJohtoRoute.cs tests\NdsPlatinumRoute.cs tests\NdsRollback.cs $files
if($LASTEXITCODE){throw 'Route harness build failed'}
if($BuildOnly){return}
$roms=@{}
foreach($file in Get-ChildItem roms -Recurse -File -Filter '*.nds'){
 $stream=$file.OpenRead()
 try{$header=[byte[]]::new(32);if($stream.Read($header,0,32) -ne 32){continue}}finally{$stream.Dispose()}
 $id=[Text.Encoding]::ASCII.GetString($header,12,4)+'-'+$header[30]
 if($Version -contains $id){$roms[$id]=$file}
}
$failures=@()
foreach($id in $Version){
 if(!$roms[$id]){throw "ROM not found for $id"}
 if($id.StartsWith('IP')){
  $source='build/nds-lab/IPKJ-run/lab-before.sav'
  $expected='11222FB11520781221C9CC88FB039E28BEC39290CB6A28DB5FFC3E16EAFB1A07'
 }elseif($id.StartsWith('CPU')){
  $source='build/nds-lab/CPUJ-run/HAKU-bag.bak'
  $expected='4E7473AACBE976DD083F49AF47667DFD233DD7DB27ED5A7A9CDE7F092F1D9CAF'
 }else{
  $source='dist/saves/NDS/POKEMON_P_APAJ01_06.sav'
  $expected='6970C069F5E4DB080852E0EF5506534D49AA33193006BC2D73885F80FCC75EE5'
 }
 if($Fixture){$source=$Fixture}
 if((Get-FileHash -LiteralPath $source).Hash -ne $expected){throw "Wrong save fixture for $id"}
 $folder=if($CheckPanel){"panel-$id"}else{"route-$id"}
 $dir=Join-Path $lab $folder
 if(!(Test-Path -LiteralPath $dir)){
  New-Item -ItemType Directory -Path $dir|Out-Null
  Copy-Item -LiteralPath $roms[$id].FullName -Destination "$dir/lake.nds"
  Copy-Item -LiteralPath $source -Destination "$dir/lake.sav"
 }
 if((Get-FileHash -LiteralPath "$dir/lake.sav").Hash -ne $expected){throw "Fixture changed in $dir"}
 if(!$CheckPanel){
  Copy-Item -Path dist/melonDS/*.dll -Destination $dir -Force
  if(!(Test-Path -LiteralPath "$dir/platforms")){Copy-Item -LiteralPath dist/melonDS/platforms -Destination $dir -Recurse}
  Copy-Item -LiteralPath $emulatorFile -Destination "$dir/melonDS.exe" -Force
 }
 # Always stage a clean test profile. An earlier run may have rewritten the TOML.
 $base=$dir.Replace('\','/')
 $config=@('LimitFPS = true','FastForwardFPS = 1000.0','PauseLostFocus = false','AudioSync = false','[Instance0]',
  "SaveFilePath = `"$base`"","SavestatePath = `"$base`"",'[Instance0.Keyboard]','HK_FastForward = 32',
  '[Instance0.Audio]','Volume = 0','[Savestate]','RelocSRAM = false','[Emu]','DirectBoot = true','ExternalBIOSEnable = false','[JIT]','Enable = false')
 [IO.File]::WriteAllLines("$dir/melonDS.toml",$config,[Text.UTF8Encoding]::new($false))
 if($PrepareOnly){continue}
 foreach($index in $Slot){
  $target=$Advances
  if($id.StartsWith('IP')){$target+=4*$index}
  $start=[Diagnostics.ProcessStartInfo]::new("$lab/$runnerName.exe","$folder $Delay $index $target")
  if($CheckPanel){$start.Arguments+=' --panel-only'}
  $start.UseShellExecute=$false
  $start.CreateNoWindow=$true
  $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
  $start.WorkingDirectory=$root
  $start.EnvironmentVariables['PATH']="$root\dist;"+$env:PATH
  $start.RedirectStandardError=$true
  $runner=[Diagnostics.Process]::Start($start)
  try{
   $errorsTask=$runner.StandardError.ReadToEndAsync()
   if(!$runner.WaitForExit(180000)){
    $runner.Kill()
    $runner.WaitForExit()
    throw "Test timeout $id/$index"
   }
   $errors=$errorsTask.Result
   if($runner.ExitCode){
    if($errors){Write-Warning $errors}
    $failures+="$id/$index"
   }
  }finally{$runner.Dispose()}
  Get-ChildItem -LiteralPath "$dir/test-profile" -Filter '*.log'|Sort-Object LastWriteTime|Select-Object -Last 1|Get-Content -Tail 3
  if((Get-FileHash -LiteralPath "$dir/lake.sav").Hash -ne $expected){throw "Unexpected save write in $dir"}
 }
 if((Get-FileHash -LiteralPath $source).Hash -ne $expected){throw 'Source save changed'}
}
if($failures.Count){throw "Failed scenarios $failures"}
