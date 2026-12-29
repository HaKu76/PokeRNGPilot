param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$method = $assembly.GetType('Pilot').GetMethod('MethodOne',[Reflection.BindingFlags]'NonPublic,Static')
# Pok?Finder Test/Gen3/static3.json, Emerald Totodile Method 1, advance 0.
$values = [object[]]@([uint32]1431655765, $null)
$result = $method.Invoke($null,$values)
if ($result -ne 2828921363 -or $values[1] -ne '17/7/31/29/13/14') { throw "Method 1 mismatch: $result $($values[1])" }
$static = $assembly.GetType('Pilot').GetMethod('StaticResult',[Reflection.BindingFlags]'NonPublic,Static')
$values = [object[]]@([uint32]0, $true, $null)
$result = $static.Invoke($null,$values)
if ($result -ne 3917348864 -or $values[2] -ne '17/19/20/18/3/2') { throw "Method 4 mismatch" }
$match = $assembly.GetType('Pilot').GetMethod('MatchIVs',[Reflection.BindingFlags]'NonPublic,Static')
$sample = [int[]](17,19,20,18,3,2)
$low = $sample.Clone()
$high = $sample.Clone()
$bounds = [object[]]@($sample,$low,$high)
if (!$match.Invoke($null,$bounds)) {throw "Exact IVs rejected"}
foreach ($i in 0..5) {
    $low[$i]++
    if ($match.Invoke($null,$bounds)) {throw "IV minimum ignored"}
    $low[$i]--
    $high[$i]--
    if ($match.Invoke($null,$bounds)) {throw "IV maximum ignored"}
    $high[$i]++
}
$shiny = $assembly.GetType('Pilot').GetMethod('ShinyType',[Reflection.BindingFlags]'NonPublic,Static')
foreach ($value in 0,1,7,8,15,65535) {
    $expected = if ($value -eq 0) {2} elseif ($value -lt 8) {1} else {0}
    $pidValue = [uint32](305419896 -bxor $value)
    if ($shiny.Invoke($null,@($pidValue,[uint32]305419896)) -ne $expected) {throw "Shiny XOR $value"}
}
$seeds = $assembly.GetType('Pilot').GetMethod('StaticSeeds',[Reflection.BindingFlags]'NonPublic,Static')
foreach($fourth in $false,$true){
    $perfect=[int[]](31,31,31,31,31,31)
    $floor=[int[]](0,0,0,0,0,0)
    $six=@($seeds.Invoke($null,@($floor,$perfect,$fourth,6)))
    $list=@($seeds.Invoke($null,@($perfect,$perfect,$fourth,0)))
    if (($six -join ',') -ne ($list -join ',')) {throw '6V count differs from fixed 31s'}
    $five=@($seeds.Invoke($null,@($floor,$perfect,$fourth,5)))
    if ($five.Count -le $six.Count) {throw 'Missing 5V results'}
    foreach ($seed in $five) {
        $argsIV=[object[]]@([uint32]$seed,$fourth,$null)
        [void]$static.Invoke($null,$argsIV)
        if (@($argsIV[2].Split('/') | Where-Object {$_ -eq '31'}).Count -lt 5) {throw 'Invalid 5V result'}
    }
    $expected=if($fourth){4}else{6}
    if($list.Count -ne $expected){throw "Unexpected seed count: $($list.Count)"}
    foreach($seed in $list){
        $argsIV=[object[]]@($seed,$fourth,$null)
        $null=$static.Invoke($null,$argsIV)
        if($argsIV[2] -ne '31/31/31/31/31/31'){throw 'Seed round trip failed'}
    }
}
$power = $assembly.GetType('Pilot').GetMethod('HiddenPower',[Reflection.BindingFlags]'NonPublic,Static')
foreach ($case in @(@([int[]](17,19,20,18,3,2),8,66),@([int[]](31,31,31,31,31,31),15,70),@([int[]](0,0,0,0,0,0),0,30))) {
    $values = [object[]]@($case[0],0)
    $type = $power.Invoke($null,$values)
    if ($type -ne $case[1] -or $values[1] -ne $case[2]) {throw "Hidden Power mismatch"}
}
# Exercise the packaged DAT and verify a synthetic fixture without a game dump.
$library = $assembly.GetType('Library')
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$readDat = $library.GetMethod('RomDatabase',$flags)
$check = $library.GetMethod('CheckRom',$flags)
$dat = Join-Path (Split-Path $assembly.Location) 'nointro.dat'
$db = $readDat.Invoke($null,@([string]$dat))
if ($db.Count -lt 3000) { throw 'Incomplete GBA database' }
$temp = [IO.Path]::GetTempFileName()
try {
    [IO.File]::WriteAllText($temp,'rom ( name "Fixture.gba" size 3 sha1 a9993e364706816aba3e25717850c26c9cd0d89d )')
    $fixture = $readDat.Invoke($null,@($temp))
    [IO.File]::WriteAllText($temp,'abc')
    if ($check.Invoke($null,@($temp,$fixture))[2] -ne 'Fixture.gba') { throw 'Known ROM missed' }
    [IO.File]::WriteAllText($temp,'abd')
    if ($check.Invoke($null,@($temp,$fixture))[2]) { throw 'Changed ROM matched' }
} finally {
    Remove-Item -LiteralPath $temp
}

$pilotType=$assembly.GetType('Pilot')
$offset=$pilotType.GetMethod('DefaultOffset',$flags)
foreach($species in 277,280,283){
    foreach($code in 'BPEJ','BPEE','BPEF','BPED','BPES','BPEI','AXVJ','AXPJ'){if($offset.Invoke($null,@($code,0,$species,11001)) -ne '2'){throw 'Starter offset missing'}}
    foreach($other in @(@('AXPJ',1,$species,11001),@('AXVJ',1,$species,11001),@('BPEE',1,$species,11001),@('BPEJ',1,$species,11001),@('BPEJ',0,$species,14001))){
        if($offset.Invoke($null,$other) -ne ''){throw 'Unverified offset inherited'}
    }
}
$ivs=$assembly.GetType('Pilot+TeamPanel').GetMethod('IvText',$flags).Invoke($null,@([long]4570957))
if($ivs -ne '13/26/15/4/0/11'){throw 'Incorrect live IV order'}

# Route 119, same PID across three IV call patterns. Raw order is HP/Atk/Def/Spe/SpA/SpD.
$identify=$assembly.GetType('Pilot+FieldWindow').GetMethod('Identify',[Reflection.BindingFlags]'NonPublic,Static')
foreach($pattern in @(@('H1',4,15,6,4,12,5),@('H2',4,12,5,4,24,8),@('H4',4,15,6,4,24,8))){
    $packed=0
    for($i=1;$i -le 6;$i++){$packed=$packed -bor ($pattern[$i] -shl (5*($i-1)))}
    $actual=$identify.Invoke($null,@([uint32]0x7F9D1504,[uint32]0x3D04218D,[uint32]$packed))
    if($actual -ne $pattern[0]){throw "Expected $($pattern[0]), got $actual"}
}
