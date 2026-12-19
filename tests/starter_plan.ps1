param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$dir=Split-Path (Resolve-Path $Exe).Path
$env:PATH="$dir;$env:PATH"
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe).Path)
$pilot=$assembly.GetType('Pilot')
$fl=[Reflection.BindingFlags]'NonPublic,Static'
$method=$pilot.GetMethod('StarterPlans',$fl)
$rows=$pilot.GetMethod('idRows',$fl)
$dist=$pilot.GetMethod('idDistance',$fl)
$check=$pilot.GetMethod('ShinyType',$fl)
foreach($type in 0,1,3){
 $plans=$method.Invoke($null,@($type))
 if(!$plans.Count){throw 'Missing starter plans'}
 foreach($item in $plans){
  $fields=@{}
  foreach($field in $item.GetType().GetFields([Reflection.BindingFlags]'NonPublic,Instance')){$fields[$field.Name]=$field.GetValue($item)}
  $out=[uint32[]]::new(3)
  $n=$rows.Invoke($null,@($fields.Tid,$fields.Advance,[uint32]1,[int]$fields.Sid,-1,$out))
  if($n -ne 1 -or $out[0] -ne $fields.Advance -or ($out[1] -shr 16) -ne $fields.Sid){throw 'SID advance mismatch'}
  if($check.Invoke($null,@($fields.Pid,$out[1])) -ne $fields.Kind -or $fields.Kind -eq 0){throw 'Shiny mismatch'}
  if($dist.Invoke($null,@($fields.Tid,$fields.Seed)) -ne $fields.Distance -or $fields.Distance-$fields.Advance -lt 60001){throw 'Starter timing'}
  $ivs=$fields.IV.Split('/')
  for($i=0;$i -lt 6;$i++){if(($type -eq 0 -or $i -ne $type) -and $ivs[$i] -ne '31'){throw "Wrong IV $i"}}
 }
 Write-Output "$type $($plans.Count) plans"
}
