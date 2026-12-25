param([switch]$English,[string]$GameCode="BPEJ")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd/build/Nds;$pwd/dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$a.GetType("UI").GetField("English",[Reflection.BindingFlags]"NonPublic,Static").SetValue($null,$English.IsPresent)
$dir=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
[void][IO.Directory]::CreateDirectory($dir)
[IO.File]::WriteAllText("$dir/frame.paused","1")
$p=[Activator]::CreateInstance($a.GetType('Pilot'))
function Set-Data($obj,$name,$v){$obj.GetType().GetField($name,$f).SetValue($obj,$v)}
function Get-Data($name){$w.GetType().GetField($name,$f).GetValue($w)}
Set-Data $p romCode $GameCode
Set-Data $p bridgeDir $dir
Set-Data $p native ([Diagnostics.Process]::GetCurrentProcess())
Set-Data $p loaded $true
$t=$a.GetType('Pilot+FieldWindow')
$w=$t.GetConstructors($f)[0].Invoke(@($p,$true,$null,$null))
$w.Opacity=0
$steps=Get-Data Steps
$steps.Opacity=0
$data=$p.GetType().GetField('data',$f).GetValue($p)
$data[1]=478871552
$report=[string[]]@("731 738 1995090762 0 478871552 0 0 0","parents 282 1167022338 478871552 217 912788791 132 3286045511 478871552 0 866682034","egg 0 255 00000000 719")
Set-Data $p latestGbaReport $report
$data[0]=1995090762
try{
 $t.GetMethod("Reveal",$f).Invoke($w,@())
 $run=Get-Data run
 Write-Output "$($run.Text) enabled=$($run.Enabled) $((Get-Data live).Text)"
 if(!$run.Enabled -or (Get-Data NurserySteps) -ne 255){throw "No egg action on paused entry"}
 if($English){(Get-Data read).PerformClick()}
 $run.PerformClick()
 if((Get-Data species).SelectedIndex -ne 254){throw "Parents not read"}
 $command=[IO.File]::ReadAllText("$dir/request")
 if($command -ne "25 0 0 0 478871552"){throw "Walk request: $command"}
 Write-Output "Paused walk request OK"
}finally{
 foreach($file in 'request','frame.paused'){if(Test-Path -LiteralPath "$dir/$file"){Remove-Item -LiteralPath "$dir/$file"}}
 [IO.Directory]::Delete($dir)
}
