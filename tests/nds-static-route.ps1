# Run from the repository root after building the patched emulator and the desktop DLLs.
# Each test uses a private, hash-checked battery save at the appropriate story point.
param(
 [ValidatePattern('^(?:APAJ-6|APAE-5|ADAJ-0|ADAE-5|CPU[JE]-0|IP[KG][JEFDSI]-0|IP[KG]E-10)$')][string[]]$Version=@('APAJ-6'),
 [ValidateRange(0,2)][int[]]$Slot=@(0,1,2),
 [ValidateRange(1300,65535)][int]$Delay=1701,
 [ValidateRange(0,1000000)][int]$Advances=0,
 [string]$Fixture,
 [string]$Emulator='work/ds-build/melonDS.exe',
 [ValidatePattern('^Route[A-Za-z0-9]*$')][string]$RunnerName='Route',
 [switch]$BuildOnly,
 [switch]$ShinyJohto,
 [switch]$FirstPillar,
 [switch]$BirdRedraw,
 [switch]$Origin,
 [switch]$Celadon,
 [switch]$ManaphyEgg,
 [switch]$RepeatAide,
 [ValidateSet(122,63,23,27,147,133,175,377,378,379,440,425,442,479,480,482,483,484,485,486,487,481,488,144,145,146,490,491,492,137,447,179,194,218,138,140,142,345,347,408,410)][int]$Gift,
 [switch]$PrepareOnly,
 [switch]$CheckPanel
)
$ErrorActionPreference='Stop'
if($BirdRedraw -and !(($Gift -eq 145 -and $Delay -in 1703,5125 -and $Advances -eq 6) -or ($Gift -eq 144 -and $Delay -eq 1729 -and $Advances -eq 11))){throw 'Expected Zapdos 1703/6, 5125/6 or Articuno 1729/11'}
if($FirstPillar -and ($Gift -notin 483,484 -or ($Version -match '^CPU'))){throw 'FirstPillar requires Dialga or Palkia'}
if($Origin -and ($Gift -ne 487 -or ($Version -notmatch '^CPU[JE]-0$'))){throw 'Origin requires Platinum Giratina'}
if($RepeatAide -and ($Gift -ne 175 -or ($Version -notmatch '^IP'))){throw 'RepeatAide requires a Johto egg fixture'}
if($Gift){
 $primo=$Gift -in 179,194,218
 if(($Celadon -and $Gift -notin 122,133,137) -or (!$Celadon -and $Gift -eq 122)){throw "Incorrect Celadon prize"}
 $prize=$Celadon -or $Gift -in 63,23,27,147
 $fossil=!$prize -and !$primo -and $Gift -notin 133,175,377,378,379,440,425,442,479,480,482,483,484,485,486,487,481,488,144,145,146,490,491,492,137,447
 $pattern=if($prize){if($Gift -eq 23){'^IPK'}elseif($Gift -eq 27){'^IPG'}else{'^IP'}}elseif($Gift -eq 483){'^(ADA(J-0|E-5)|CPU[JE]-0)$'}elseif($Gift -eq 484){'^(APA(J-6|E-5)|CPU[JE]-0)$'}elseif($primo){'^IP[GK][JEFDSI]-(0|10)$'}elseif($Gift -in 133,490){'^(A[PD]A[JE]-[056]|CPU[JE]-0|IP[GK][JEFDSI]-(0|10))$'}elseif($Gift -eq 175){'^(CPU[JE]-0|IP[GK][JEFDSI]-(0|10))$'}elseif($Gift -eq 440){'^A[PD]A[JE]-[056]$'}elseif($fossil -or $Gift -in 425,442,479,480,482,483,484,485,486,487,481,488,447){'^(A[PD]A[JE]-[056]|CPU[JE]-0)$'}else{'^CPU[JE]-0$'}
 if($ShinyJohto -or $CheckPanel -or ($Version -notmatch $pattern)){throw 'Wrong gift fixture.'}
}
$cases=if($Gift){$Gift}else{$Slot}
if($ShinyJohto -and ($Version.Count -ne 1 -or $Version[0] -ne 'IPGJ-0' -or $CheckPanel -or $Advances)){
 throw 'Use -ShinyJohto with IPGJ-0 and the unmodified starter frames.'
}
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
if($CheckPanel){$runnerName='RoutePanel'}
$files=[regex]::Matches((Get-Content CMakeLists.txt -Raw),'src\\\\(\w+\.cs)') | ForEach-Object {Join-Path "$root/src" $_.Groups[1].Value}
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /r:System.IO.Compression.dll /target:winexe /define:NDS_LAB /main:Pilot /platform:x64 "/out:$lab\$runnerName.exe" tests\NdsStaticRoute.cs tests\NdsJohtoRoute.cs tests\NdsPlatinumRoute.cs tests\NdsRollback.cs tests\NdsGiftRoute4.cs $files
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
 if($Celadon){
  $source='build/johto-next/cel1/IPGE-0.sav'
  $expected='CB68C2297B245521634909C83CCBE91D5B1E126A09D06AA102382305CE31D64D'
 }elseif($prize -and $id[3] -eq 'J'){
  $source='build/johto-next/corner2/IPGJ-0.sav'
  $expected='16D69CD0DD5669B330B00BF6B3A72F7DB7DB8BEA09C0B0BD90D96578B58D7E8D'
 }elseif($prize){
  $source='build/johto-next/counter1/IPGE-0.sav'
  $expected='A76C0D5F407C3A3FC67E9BF4F0D170D80E683B46683815447B9CAF737FEC42D4'
 }elseif($Gift -eq 490 -and $id.StartsWith('IP')){
  $source='build/johto-next/mana4/IPGJ-0.sav'
  $expected='5CEE29D2A6CAD07E1A94C43614899FDE6B0794A35E70E124215C5EE5B8E17A12'
 }elseif($Gift -eq 175 -and $id.StartsWith('IP')){
  $source='build/johto-next/aide-before.sav'
  $expected='36EEECE7FEB8215BEDD59E330C7D9425DF9F6DAB573EED6B13BCC547DCB748B6'
 }elseif($primo){
  $source='build/johto-primo/primo-entrance.sav'
  $expected='5F3B93331F535B7CED09A53E2FDFD1E66ACA5018609F9A85E1C3FA5D84EE7EEF'
 }elseif($Gift -eq 440){
  $source='build/dp-happiny/APAJ-440-one.sav'
  $expected='8CF0403801FF10905D57B4C33EEB4F87D524660A65EEA85DBF2C584423598A09'
 }elseif($Gift -eq 137){
  $source='build/riolu-prep/pory4/lake.sav'
  $expected='843E306A6E696DD6A9FB701988EDE15AEAF3194E41E8036297594C1EA689E25C'
 }elseif($Gift -eq 447){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/entryPt/lake.sav'
   $expected='45C74BD6FDA12670B583903A7DE334B0F9D24B5553E83306B7D8AE91F854C724'
  }else{
   $source='build/riolu-prep/DP-447-ready.sav'
   $expected='53B31C15E55D31ECB40229CC1E17132D818172CD412668F41B36E7B2F75479DB'
  }
 }elseif($Gift -in 377,378,379){
  $indexRegi=379-$Gift
  $source="build/riolu-prep/regiWalk$indexRegi/lake.sav"
  $expected=@('65AE3677814C84BAAEF968C915018C46582C6F4FFD2F05539DCB3C6763F9C788',
              '583296046920641B0B8BD06649E27A1EFDE4EAED43FF8B8E6D24362BBDC6144C',
              '35843419B63A086CD22AE95FC6C54474ADD40E54997F583E66DDE3CF4A64FA39')[$indexRegi]
 }elseif($Gift -eq 483 -and $id.StartsWith('CPU')){
  $source='build/riolu-prep/rift0/lake.sav'
  $expected='A5AD43D6974F7E6A789930968666374DEE8E4371E68B2A881486E7D60B81601F'
 }elseif($Gift -eq 484 -and $id.StartsWith('CPU')){
  $source='build/riolu-prep/riftchain/lake.sav'
  $expected='A4D4C4E5EB0394DAD6BDA1E99D3D14CC4FA71DF1FFDCCFDAC525FCCAAFF222ED'
 }elseif($FirstPillar -and $Gift -eq 483){
  $source='build/riolu-prep/firstDia/lake.sav'
  $expected='28D9119A5DA3DF2BAF776F163E0BACBB236FF784204F1671DD7C619086836CE9'
 }elseif($FirstPillar){
  $source='build/riolu-prep/firstPearl/lake.sav'
  $expected='4F42506127C72FE249CA714B2958796C30FD7D05D85CF5518F644AB1082AEC5B'
 }elseif($Gift -eq 483){
  $source='build/riolu-prep/spearDia/lake.sav'
  $expected='C1735100F9B3D4A01B32F04E0D0C32870EF1D762E75A42B98AAF8B9EB234C119'
 }elseif($Gift -eq 484){
  $source='build/riolu-prep/spearSave/lake.sav'
  $expected='58B5D893F9329DA3F858F31428F06C67CAFA924B910D16CA92699F458B6EE52B'
 }elseif($Origin){
  $source='build/riolu-prep/dwsave2/lake.sav'
  $expected='18B1BFCDB3185F2EDFD7239466A10587949ED602FE9DA7E13BAB2830B9A6FF33'
 }elseif($Gift -eq 487){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/girPt/lake.sav'
   $expected='AE64A1EF8D391B783CC7A5CCB9D5421A879C16DEFBCDB437A92EA9E67A4968CE'
  }else{
   $source='build/riolu-prep/girPrep/lake.sav'
   $expected='261CC07CB2193CABD17E0929FCAE569E4EF40F10F1934A850E53EAD5AB260C40'
  }
 }elseif($Gift -in 144,145,146){
  $source='build/riolu-prep/oakwait/lake.sav'
  $expected='09429EEE5A0DE2A4291E8921190FD3D5EBBC87310F8ED9FB9CB59AB9C40B0DE2'
 }elseif($Gift -in 481,488 -and !$id.StartsWith('CPU')){
  $source="build/riolu-prep/dpwait$Gift/lake.sav"
  $expected=if($Gift -eq 481){'B6ED76170F12F8A740A1643F42CCCC5D1A3E3B00F341622EBDCB96453CB98C7E'}else{'21D46A820DE5E634F7B6B463658E9DD0563C23CF235C34528AB4E39CB94BB444'}
 }elseif($Gift -in 481,488){
  $source="build/riolu-prep/wait$Gift/lake.sav"
  $expected=if($Gift -eq 481){'E5AEA6E4C161A467A719075AD81C2AED81351036A1337052D6F1F90C117CDF2F'}else{'C9D403D16F82AB47121A6F7499CA4C9411FE7F5FA347313E1DC8950AC80247BD'}
 }elseif($Gift -eq 490 -and !$id.StartsWith('CPU')){
  $source='build/riolu-prep/dpmanawait/lake.sav'
  $expected='575E680D3EB15A5AFD816075FA375F3BF33AEB60B437710C3C4BE3AE9A9DB366'
 }elseif($Gift -eq 490){
  $source='build/riolu-prep/manawait/lake.sav'
  $expected='8B3DC6AE773473EC843139EFB48C5DF436EE2E34313C79D7B141E62E1A80B476'
 }elseif($Gift -in 491,492){
  $source="build/riolu-prep/wait$Gift/lake.sav"
  $expected=if($Gift -eq 491){'FA682E3F7DC627E16BA457D7AEC19F65DFEAF3D9003F5071962701D196446DED'}else{'43052115963560564A60E7771ADB2345B95ED065891256F283955CBA56C1EF2C'}
 }elseif($Gift -eq 486){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/gigaPt/lake.sav'
   $expected='CFD9CF2EBECB7026567BD9B30560FCF95392BBDD020294D83F605CA3445AA9A4'
  }else{
   $source='build/riolu-prep/gigaDP/lake.sav'
   $expected='1146EBD718EA4565D5137B6F60BE7835711308F6AA54F95F7AA4BB5F3CE48497'
  }
 }elseif($Gift -eq 485){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/heat1Pt/lake.sav'
   $expected='EAF3347B3DFD2333BF7D15CCC0274CC832619A4F53B957136797245164E8C0E0'
  }else{
   $source='build/riolu-prep/heat1DP/lake.sav'
   $expected='0DD40E51B51B9CB4D685F0A1DD559E19063D67D64DE1B9CBC73AF2F19BC06A9E'
  }
 }elseif($Gift -eq 480){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/ux3Pt/lake.sav'
   $expected='EFE87B3B088021D37C0AF9C408C5452DB953CCA2B7A2D108DBC28D2CE21DE5D4'
  }else{
   $source='build/riolu-prep/ux3DP/lake.sav'
   $expected='A4183A70F8924ACBD012DF313D763D4E7F7DAA170FB55874C7A1E7882732DD27'
  }
 }elseif($Gift -eq 482){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/az3Pt/lake.sav'
   $expected='45D228DF2F475D5C1529922151A769FA0D94A9A0A3BE99382C84A650033A0A4C'
  }else{
   $source='build/riolu-prep/az3DP/lake.sav'
   $expected='B71A65D36929C7EB4546852F16AC0F0009F50071B6ECC9A206AE1762B1AC0E24'
  }
 }elseif($Gift -eq 479){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/nativeTVPt/lake.sav'
   $expected='C680EE75907B7F26DBAD60CB240ACA45219C15AFC40FE9DF4455B2244BC38BED'
  }else{
   $source='build/riolu-prep/readyTVDP/lake.sav'
   $expected='F3E28EE304C800F1CE4B01C49AD34A09BBD2E09F14EA046677FCCCB056F074A0'
  }
 }elseif($Gift -eq 442){
  if($id.StartsWith('CPU')){
   $source='build/riolu-prep/Pt-442-h2.sav'
   $expected='90ADC60EB492B19CFEDEEDC650D59A2E131E3DF4E5AEEB0E46A9EC84BD4973FF'
  }else{
   $source='build/riolu-prep/DP-442-h2.sav'
   $expected='F3198F4059DE667FD84B8288BCF73A1BCB350E89319381605532D3822C926461'
  }
 }elseif($Gift -eq 425){
  if($id.StartsWith('CPU')){
   $source='build/drifloon4/CPUJ-425-ready.bak'
   $expected='B538E65ED0670775C65A3BA3CB64D40DD71BB5A95767D9B2CF01F90E4A8A434B'
  }else{
   $source='build/drifloon4/APAJ-425-ready.bak'
   $expected='5869FF021ED2BC46FE47BD11416D9B7FEAEC1C95EB7CB4751951CE9BD774D17D'
  }
 }elseif($Gift -eq 133 -and $id.StartsWith('IP')){
  $source='build/johto-next/bill1/IPGJ-0.sav'
  $expected='F5E5A01BFC783C2EDF268A01BAE59DA1ACABAB4D16AF103F653FA89D7779D467'
 }elseif($Gift -eq 133 -and !$id.StartsWith('CPU')){
  $source='build/dp-eevee/APAJ-133-ready.bak'
  $expected='66B943C9F526DC98BA53518A806738A495A8AB7C45BD0416A7CFB01B77DBB696'
 }elseif($Gift -eq 133){
  $source='build/Gen4Story/eevee/CPUJ-pre.sav'
  $expected='6A9CA25B8B71F114351B67A12DB64956DF40A6232FFBFC370710EC00624B7F69'
 }elseif($fossil -and $id.StartsWith('CPU')){
  $source='build/Gen4Story/pt-fossil/CPUJ-408-ready.bak'
  $expected='D334152A6C53BC83FFE6195E80A92271D22A44AF491DA014915F5D4E800AE073'
 }elseif($fossil){
  $source='build/dp-fossil/APAJ-408-ready.bak'
  $expected='3AADB364679EB2975C156A22836FA2FB39175861292EABEDF4D60C89B5BD445A'
 }elseif($Gift){
  $source='build/Gen4Story/pt-before.sav'
  $expected='DBE116EA0B126EC120425A93463935DC2BB2D9C3D0D5311FE206AF5A9B2AA61D'
 }elseif($id.StartsWith('IP')){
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
 if($ManaphyEgg -and ($Gift -ne 490 -or $Advances -ne $(if($id.StartsWith('IP')){17}else{10}))){throw 'Unexpected Manaphy frame'}
 $folder=if($Celadon){"story-$Gift-celadon-$id"}elseif($ManaphyEgg){"story-490-egg-$id"}elseif($Gift -eq 484 -and $id.StartsWith("CPU")){"story-484-chain-$id"}elseif($FirstPillar){"story-$Gift-first-$id"}elseif($Origin){"story-487-origin-$id"}elseif($CheckPanel){"panel-$id"}elseif($Gift -eq 175){"story-$id"}elseif($Gift){"story-$Gift-$id"}else{"route-$id"}
 $dir=Join-Path $lab $folder
 if(!(Test-Path -LiteralPath $dir)){
  New-Item -ItemType Directory -Path $dir|Out-Null
  $staged=Join-Path $lab "route-$id/lake.nds"
  if(($primo -or $prize) -and !(Test-Path -LiteralPath $staged)){$staged=Join-Path $lab "$id-run/$id.nds"}
  if($Gift -and (Test-Path -LiteralPath $staged) -and (Get-FileHash $staged).Hash -eq (Get-FileHash $roms[$id].FullName).Hash){
   # Share only a verified lab copy of the read-only ROM. Saves stay private.
   New-Item -ItemType HardLink -Path "$dir/lake.nds" -Target $staged|Out-Null
  }else{Copy-Item -LiteralPath $roms[$id].FullName -Destination "$dir/lake.nds"}
  Copy-Item -LiteralPath $source -Destination "$dir/lake.sav"
 }
 $originalHash=$expected
 if($fossil -and $Gift -ne 408){
  $expected=python -B tests/nds_fossil_fixture.py $source "$dir/lake.sav" $Gift
  if($LASTEXITCODE){throw 'Cannot stage museum fixture'}
 }
 if((Get-FileHash -LiteralPath "$dir/lake.sav").Hash -ne $expected){throw "Fixture changed in $dir"}
 if(!$CheckPanel){
  # All lab processes inherit the same read-only Qt and codec DLL directory.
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
 foreach($index in $cases){
  $target=$Advances
  if(!$Gift -and $id.StartsWith('IP')){$target+=4*$index}
  $start=[Diagnostics.ProcessStartInfo]::new("$lab/$runnerName.exe","$folder $Delay $index $target")
  if($Gift){$start.Arguments+=' --gift4'}
  if($CheckPanel){$start.Arguments+=' --panel-only'}
  if($ShinyJohto){$start.Arguments+=' --shiny-johto'}
  $start.UseShellExecute=$false
  $start.CreateNoWindow=$true
  $start.EnvironmentVariables['PRP_BIRD_REDRAW']=if($BirdRedraw){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_FIRST_PILLAR']=if($FirstPillar){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_CELADON']=if($Celadon){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_MANAPHY_EGG']=if($ManaphyEgg){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_ORIGIN']=if($Origin){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_REPEAT_AIDE']=if($RepeatAide){'1'}else{'0'}
  $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
  $start.WorkingDirectory=$root
  $start.EnvironmentVariables['PATH']="$root\dist;$root\dist\melonDS;"+$env:PATH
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
 if((Get-FileHash -LiteralPath $source).Hash -ne $originalHash){throw 'Source save changed'}
}
if($failures.Count){throw "Failed scenarios $failures"}
