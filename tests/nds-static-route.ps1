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
 [switch]$Vermilion,
 [switch]$TowerRedraw,
 [switch]$BirdRedraw,
 [switch]$Origin,
 [ValidateSet(12,14,16)][int]$ElectrodeZ=12,
 [switch]$Door,
 [switch]$BurnedTower,
 [switch]$Haku=$true,
 [switch]$Celadon,
 [switch]$Shrine,
 [switch]$ManaphyEgg,
 [switch]$RepeatAide,
 [ValidateSet(243,244,100,74,109,101,130,131,1,4,7,252,255,258,72,236,143,185,122,63,23,27,147,133,175,377,378,379,440,425,442,479,480,482,483,484,485,486,487,481,488,144,145,146,150,245,249,250,380,381,382,383,384,490,491,492,137,447,179,194,218,138,140,142,345,347,408,410)][int]$Gift,
 [switch]$PrepareOnly,
 [switch]$CheckPanel
)
$ErrorActionPreference='Stop'
if($BurnedTower -and ($Gift -ne 245 -or $Door -or $Fixture -or $CheckPanel -or $Advances -ne 0)){throw 'Expected a Burned Tower Suicune test'}
if($TowerRedraw -and !($Gift -eq 244 -and $Delay -in 1718,1743 -and $Advances -eq 5)){throw "Expected Entei 1718/5 or 1743/5"}
if($BirdRedraw -and !(($Gift -eq 145 -and $Delay -in 1703,5125 -and $Advances -eq 6) -or ($Gift -eq 144 -and $Delay -eq 1729 -and $Advances -eq 11))){throw 'Expected Zapdos 1703/6, 5125/6 or Articuno 1729/11'}
if($FirstPillar -and ($Gift -notin 483,484 -or ($Version -match '^CPU'))){throw 'FirstPillar requires Dialga or Palkia'}
if($Origin -and ($Gift -ne 487 -or ($Version -notmatch '^CPU[JE]-0$'))){throw 'Origin requires Platinum Giratina'}
if($RepeatAide -and ($Gift -ne 175 -or ($Version -notmatch '^IP'))){throw 'RepeatAide requires a Johto egg fixture'}
if($Gift){
 $primo=$Gift -in 179,194,218
 if(($Celadon -and $Gift -notin 122,133,137) -or (!$Celadon -and $Gift -eq 122)){throw "Incorrect Celadon prize"}
 if($Shrine -and ($Gift -ne 147 -or $Celadon)){throw 'Shrine requires Dratini'}
 $prize=$Celadon -or (!$Shrine -and $Gift -in 63,23,27,147)
 $fossil=!$Shrine -and $Gift -notin 243,244,100,74,109,101,130,131,1,4,7,252,255,258,72,236,143,185 -and !$prize -and !$primo -and $Gift -notin 133,175,377,378,379,440,425,442,479,480,482,483,484,485,486,487,481,488,144,145,146,150,245,249,250,380,381,382,383,384,490,491,492,137,447
 if($Vermilion -and $Gift -notin 380,381){throw "Expected Latias or Latios"}
 $pattern=if($Vermilion){if($Gift -eq 380){"^IPK"}else{"^IPG"}}elseif($Gift -in 483,484,487 -and $Version -match '^IP'){'^IP'}elseif($Gift -in 249,250){"^IP"}elseif($Gift -eq 381){"^IPK"}elseif($Gift -eq 380){"^IPG"}elseif($Gift -eq 382){"^IPK"}elseif($Gift -eq 383){"^IPG"}elseif($Gift -eq 384){"^IP"}elseif($Gift -in 144,145,146,150,245 -and $Version -match "^IP"){"^IP"}elseif($fossil -and $Version -match '^IP'){'^IP[GK][JEFDSI]-(0|10)$'}elseif($Shrine){'^IP'}elseif($Gift -in 243,244,100,74,109,101,130,131,1,4,7,252,255,258,72,236,143,185){'^IP'}elseif($prize){if($Gift -eq 23){'^IPK'}elseif($Gift -eq 27){'^IPG'}else{'^IP'}}elseif($Gift -eq 483){'^(ADA(J-0|E-5)|CPU[JE]-0)$'}elseif($Gift -eq 484){'^(APA(J-6|E-5)|CPU[JE]-0)$'}elseif($primo){'^IP[GK][JEFDSI]-(0|10)$'}elseif($Gift -in 133,490){'^(A[PD]A[JE]-[056]|CPU[JE]-0|IP[GK][JEFDSI]-(0|10))$'}elseif($Gift -eq 175){'^(CPU[JE]-0|IP[GK][JEFDSI]-(0|10))$'}elseif($Gift -eq 440){'^A[PD]A[JE]-[056]$'}elseif($fossil -or $Gift -in 425,442,479,480,482,483,484,485,486,487,481,488,447){'^(A[PD]A[JE]-[056]|CPU[JE]-0)$'}else{'^CPU[JE]-0$'}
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
 if($fossil -and $id.StartsWith('IP')){
  $source='build/johto-next/pewter3/IPGJ-0.sav'
  $expected='0BE80683D69F5C2917005E077B660390C7597429A7536E4D538C1B7783054374'
 }elseif($Gift -in 252,255,258){
  $source='build/johto-next/stevenonce252/IPGJ-0.sav'
  $expected='9C7A4E3E3CCB176F0F9C1238F629394FFE11264ACB9035F945F23BAC69912C22'
 }elseif($Gift -in 1,4,7){
  $source="build/johto-next/oakball$Gift/IPGJ-0.sav"
  $expected=@('7ADC8FA03FF5F908A0DEECF149277E825B34AB78FBA760727E4238A82CE63575','857EB458F194E4C46D6D4009F3AA2F4EDD7BF0E0DE906675A7CFE1DCCA1EC8C9','A22180B215E863D76C2400B5F0AC4D7BB0FAC2E0DF24A92D7948448DF2C8D62D')[($Gift-1)/3]
 }elseif($Gift -eq 72){
  $source='build/johto-next/cian2/IPGJ-0.sav'
  $expected='7F1D89815A0EE642FD6D6D0DD7D1B9B0C705A25DCB6C7749B5E670B35BCE7635'
 }elseif($Gift -eq 236){
  $source='build/johto-next/tyro2/IPGJ-0.sav'
  $expected='0D54ED393695A65BAE6248019A125F40FDC57EBAD11962128674122E086DC630'
 }elseif($Shrine){
  $source='build/johto-next/dratini1/IPGJ-0.sav'
  $expected='16F39BB55898C05502E4DE31DEE5258CC572E0FEF79348F6103EC57CC195CDA0'
 }elseif($Gift -eq 131){
  $source='build/johto-next/lap1/west.sav'
  $expected='D539673E4E118653157A02797F1C179D76B8A579EEBB5D36F50805CB27E6BEE4'
 }elseif($Gift -eq 130){
  $source='build/johto-next/lakehit3/IPGJ-0.sav'
  $expected='A2766AE16A342652AF7B5B701C25CCAC5ED1CCC113E40BF743716F29F17A03FB'
 }elseif($Gift -eq 101){
  $source="build/johto-next/power$ElectrodeZ/IPGJ-0.sav"
  $expected=@{12='C0992DE20A4D6F1083B1D80A61CB5D90B8ACF94A0B830F3DDEB3DBEDD739EEF5';14='689B0F63D3D01C9E6069A30A5D3496B6B5FCA8AA46010F7DA83C70CA39054F1A';16='FE0369000FC0782ABC4E9022AC6D198DE8A4906241794603A37267151E15FFE1'}[$ElectrodeZ]
 }elseif($Gift -in 100,74,109){
  $x=@{100=13;74=15;109=12}[$Gift]
  $source="build/johto-next/floor$x/IPGJ-0.sav"
  $expected=@{100='C6A54786425C4C00488B0866D48BCEC199E3B6195419679787C7A163228630EE';74='9C4F3C00AE36BC213FC46BA9151EA252011506652BF7FD84EBB6B85F64094C8C';109='D0D761FF19FDB75739AC685D7C916316CBA63FD19A4AFA8CB5840CE68B6C9DDF'}[$Gift]
 }elseif($Gift -eq 143){
  $source='build/johto-next/lax143c/IPGJ-0.sav'
  $expected='C6C7D0D66169E750C05C9B7B6BEC9CD4F50CCFBF9A9187807C3A3E37E3D959CC'
 }elseif($Gift -eq 185){
  $source='build/johto-next/tree4/IPGJ-0.sav'
  $expected='4C45388FA86AA142FD936DAAAC3D314A1CB6562263D9D85DF6985AA2013410F5'
 }elseif($Celadon){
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
 }elseif($Gift -in 483,484,487 -and $id.StartsWith('IP')){
  $source="build/johto-next/sjtest$Gift/IPGJ-0.sav"
  $expected=@{483='85018F6AE3563BAC10E7F89D76F851C3AD6AE051428DA020ECB1B851103EEE04';484='7A9CC4BEE8A258F7E56E6EA51B7C3C4E1F7BBEBBE0A68F065CE40CAFD090D522';487='C50DC7865F688086970513377BDFA7792E54F32EABAB8B29D985E1AAA120B038'}[[int]$Gift]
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
 }elseif($Gift -in 243,244){
  $source="build/johto-next/burnface/IPGJ-0.sav"
  $expected='B3628A994E0213CD029801BB5C6C422998FB0524181D21C3B05B3B793B178021'
 }elseif($Gift -in 249,250){
  $source="build/johto-next/wf$Gift/IPGJ-0.sav"
  $expected=@('911AED62C9BF8C2C64633EBC091F0A7287CF4F7497D7C11878B6DFAA2704B997','533CAE9E30D9D4632734D763CFF79FDFD8F926845C9314ED713538C3499DB046')[$Gift-249]
 }elseif($Vermilion){
  $source="build/johto-next/verstart/IPGJ-0.sav"
  $expected="B6AE6761EAD34C8AEA0E84A23F9BF7BC366411905627D4F64DDE7232D4A8E1E2"
 }elseif($Gift -in 380,381){
  $source=if($Gift -eq 381){'build/johto-next/front381/POKEMON_HG_IPKJ01_00.sav'}else{'build/johto-next/front380/IPGJ-0.sav'}
  $expected=@('9DF67F1996118AED761F907118AB2721BA22170EC61A1CB93767F63C9AF43BE9','0476A3CADC7B2152F27DBB9787462100E7F69C94C1F4EAD5FD3BA8441C6F573F')[$Gift-380]
 }elseif($Gift -in 382,383,384){
  $source=if($Gift -eq 382){'build/johto-next/walk382b/POKEMON_HG_IPKJ01_00.sav'}else{"build/johto-next/walk${Gift}b/IPGJ-0.sav"}
  $expected=@('C6692FC6238750C401C5C857E195F0B8CC6CF4A987F9E3773201400C06F8A1B7','462CFBD0E3B568CA2C1B36088DD894A8CFFA5F638562009F6321BFF0E2A881B1','F4FC37D83F3947DFC5305A332D4F9A873666E9EA43BB342CAE0B3DD5B9A947C0')[$Gift-382]
 }elseif($Gift -in 144,150 -and $id.StartsWith('IP')){
  $source="build/johto-next/ice$Gift/IPGJ-0.sav"
  $expected=if($Gift -eq 144){'F753422B9FE7EC42D563BCA3D0C737FE801E754142A90559D6100213827BD2B9'}else{'4AD1760CC25FF9366D490903337C857BFDB37E3E8A928F246F176D4AA10467CF'}
 }elseif($BurnedTower -and $id.StartsWith('IP')){
  $source='work/nds-suicune/front.sav'
  $expected='6AB903628A1913CC352EB052AE9F6EEA0C985B32D83CAA6CC654CEBF94E50874'
 }elseif($Gift -eq 245 -and $id.StartsWith('IP')){
  $source='build/johto-next/sui245/IPGJ-0.sav'
  $expected='7CEF2F79E6D2453A34F2CE3E66F0511145D28AEF2C1A88954EAE973D953D1088'
 }elseif($Gift -eq 145 -and $id.StartsWith('IP')){
  $source='build/johto-next/zap145/IPGJ-0.sav'
  $expected='3B0FE9074DAD968D4AF79397F26CC149F448D36C2173A549DFBAB883BAECCB43'
 }elseif($Gift -eq 146 -and $id.StartsWith('IP')){
  $source='build/johto-next/mollow/IPGJ-0.sav'
  $expected='B540C06FBE653D3992EDC1CE537A34290D3B98C644A427AA76B98029AEC92576'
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
 if($Door){
  if(!$id.StartsWith('IP') -or $Gift -or $CheckPanel -or $ShinyJohto){throw 'Expected HGSS door starter'}
  $source='build/nds-lab/story-accept-IPKJ-0/door.sav'
  $expected='EA110E25EB591ED040A3490E451CC4843C86315C8A0368D1F44F678E15F2EBE1'
 }
 if($Fixture){$source=$Fixture}
 if((Get-FileHash -LiteralPath $source).Hash -ne $expected){throw "Wrong save fixture for $id"}
 if($ManaphyEgg -and ($Gift -ne 490 -or $Advances -ne $(if($id.StartsWith('IP')){17}else{10}))){throw 'Unexpected Manaphy frame'}
 $folder=if($Celadon){"story-$Gift-celadon-$id"}elseif($ManaphyEgg){"story-490-egg-$id"}elseif($Gift -eq 484 -and $id.StartsWith("CPU")){"story-484-chain-$id"}elseif($FirstPillar){"story-$Gift-first-$id"}elseif($Origin){"story-487-origin-$id"}elseif($CheckPanel){"panel-$id"}elseif($Gift -eq 175){"story-$id"}elseif($Gift){"story-$Gift-$id"}else{"route-$id"}
 if($Vermilion){$folder="story-$Gift-release-$id"}
 if($TowerRedraw){$folder="route-redraw-244-$id"}
 if($Gift -eq 101 -and $ElectrodeZ -ne 12){$folder="story-101-z$ElectrodeZ-$id"}
 if($Shrine){$folder="story-147-shrine-$id"}
 if($Door){$folder="door-$id"}
 if($BurnedTower){
  if((Get-PSDrive -Name C).Free -lt 8.2GB){throw 'Low disk space for Burned Tower trial'}
  $folder="story-245-tower-$id"
 }
 $dir=Join-Path $lab $folder
 if(!(Test-Path -LiteralPath $dir)){
  New-Item -ItemType Directory -Path $dir|Out-Null
  Copy-Item -LiteralPath $source -Destination "$dir/lake.sav"
 }
 python -B tests/nds_lab_storage.py $roms[$id].FullName "$dir/lake.nds"
 if($LASTEXITCODE){throw "Cannot stage ROM for $id"}
 $originalHash=$expected
 if($fossil -and ($Gift -ne 408 -or $id.StartsWith('IP'))){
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
  $start.EnvironmentVariables['PRP_VERMILION']=if($Vermilion){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_TOWER_REDRAW']=if($TowerRedraw){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_BIRD_REDRAW']=if($BirdRedraw){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_FIRST_PILLAR']=if($FirstPillar){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_SHRINE']=if($Shrine){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_CELADON']=if($Celadon){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_MANAPHY_EGG']=if($ManaphyEgg){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_ORIGIN']=if($Origin){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_REPEAT_AIDE']=if($RepeatAide){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_ELECTRODE_Z']=[string]$ElectrodeZ
  $start.EnvironmentVariables['PRP_LAB_DOOR']=if($Door){'1'}else{'0'}
  $start.EnvironmentVariables['PRP_BURNED_TOWER']=if($BurnedTower){'1'}else{'0'}
  $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
  $start.WorkingDirectory=$root
  $labPath=python -B "$PSScriptRoot/nds_lab_storage.py" --runtime
  if($LASTEXITCODE -or !$labPath){throw 'Missing NDS lab runtime'}
  $start.EnvironmentVariables['PATH']="$labPath;"+$env:PATH
  $start.RedirectStandardError=$true
  $prior=$expected
  if($Haku){
   $originalBattery=[IO.File]::ReadAllBytes("$dir/lake.sav")
   $expected=python -B tests/nds_haku.py "$dir/lake.sav" $prior
   if($LASTEXITCODE){throw 'Cannot stage HAKU'}
   $start.EnvironmentVariables['PRP_HAKU']='1'
  }
  try{
  $runner=[Diagnostics.Process]::Start($start)
  try{
   if(!$runner.HasExited){$runner.PriorityClass=[Diagnostics.ProcessPriorityClass]::BelowNormal}
   $errorsTask=$runner.StandardError.ReadToEndAsync()
   # Mystri Stage includes the full creation cinematic on each cold boot.
   $timeout=if($id.StartsWith('IP') -and $Gift -in 483,484,487){360000}else{180000}
   if(!$runner.WaitForExit($timeout)){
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
  }finally{
   if($Haku){
    [IO.File]::WriteAllBytes("$dir/lake.sav",$originalBattery)
    $expected=$prior
   }
  }
 }
 if((Get-FileHash -LiteralPath $source).Hash -ne $originalHash){throw 'Source save changed'}
}
if($failures.Count){throw "Failed scenarios $failures"}
