param([string]$Executable='build/Release/PokeRNGPilot.exe',[string]$Vectors='work/pf-latest/Test/Gen5/id5.json')
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Executable).Path)
$dt=$a.GetType("DsTrainer")
$flags=[Reflection.BindingFlags]'NonPublic,Static'
foreach($case in (Get-Content $Vectors -Raw|ConvertFrom-Json).generate){
 $v=[uint64]$case.seed
 $n=$dt.GetMethod('Intro',$flags).Invoke($null,@($v,($case.name -eq 'Black 2')))
 for($i=0;$i -lt $n;$i++){$v=$dt.GetMethod('Next',$flags).Invoke($null,@($v))}
 foreach($row in $case.results){
 $id=$dt.GetMethod('Pair5',$flags).Invoke($null,@($v))
 if($n -ne $row.advances -or ($id -band 65535) -ne $row.tid -or ($id -shr 16) -ne $row.sid){throw "PF mismatch $n"}
 $v=$dt.GetMethod('Next',$flags).Invoke($null,@($v));$n++
 }
 "PF OK $($case.name)"
}

$match=$a.GetType('Pilot+DsIds').GetMethod('Match5',$flags)
foreach($value in 0,1,7,8,65535){
 $pair=[uint32]$value
 $gift=$match.Invoke($null,@($pair,[uint32]0,$false))
 $encounter=$match.Invoke($null,@($pair,[uint32]0,$true))
 if($gift -ne ($value -lt 8) -or $encounter -ne ($value -lt 8 -and $value%2 -eq 0)){throw "PID filter mismatch $value"}
}
'PID and XOR OK'
