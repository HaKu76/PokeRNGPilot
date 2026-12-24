param($dir)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd/build/Nds;$pwd/dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$p=[Activator]::CreateInstance($a.GetType('Pilot'))
function Set-Data($obj,$name,$v){$obj.GetType().GetField($name,$f).SetValue($obj,$v)}
function Get-Data($name){$w.GetType().GetField($name,$f).GetValue($w)}
Set-Data $p romCode "BPEJ"
Set-Data $p bridgeDir $dir
Set-Data $p native ([Diagnostics.Process]::GetCurrentProcess())
Set-Data $p loaded $true
$t=$a.GetType('Pilot+FieldWindow')
$w=$t.GetConstructors($f)[0].Invoke(@($p,$true,$null,$null))
$w.Opacity=0
$w.Show()
$data=$p.GetType().GetField('data',$f).GetValue($p)
$end=[datetime]::UtcNow.AddSeconds(60)
$started=$false
while([datetime]::UtcNow -lt $end){
 [Windows.Forms.Application]::DoEvents()
 Start-Sleep -Milliseconds 8
 try{$lines=[IO.File]::ReadAllLines("$dir/frame")}catch{continue}
 $egg=$lines -like 'egg *'
 $parent=$lines -like 'parents *'
 if(!$egg -or !$parent){continue}
 $parts=$egg[0].Split()
 $x=[long[]]$lines[0].Split()
 $data[0]=$x[2];$data[1]=$x[4]
 Set-Data $w NurseryTimer ([uint32]$parts[4])
 Set-Data $w NurserySteps ([int]$parts[2])
 Set-Data $w NurseryParents $parent[0]
 $t.GetMethod('Report',$f).Invoke($w,@($x,$null,$null))
 if(!$started){
  (Get-Data read).PerformClick()
  (Get-Data species).Text
  (Get-Data compatibility).Text
  $ivs=((Get-Data parents)|ForEach-Object Value) -join ','
  if($ivs -ne '23,9,3,6,27,16,18,5,1,26,25,17' -or (Get-Data compatibility).SelectedIndex -ne 0 -or (Get-Data species).SelectedIndex -ne 254){throw "Unexpected parents $ivs"}
  $t.GetMethod('Submit',$f,$null,[type[]]@(),$null).Invoke($w,@())
  $started=$true
 }
 if($prev -ne $x[5]){$prev=$x[5];Write-Output "$prev $($lines[0]) $((Get-Data status).Text) $((Get-Data summary).Text)"}
 if($x[5] -eq 11){Write-Output $egg;exit 0}
 if($x[5] -lt 0){break}
}
throw "failed $((Get-Data summary).Text) $((Get-Data status).Text)"
