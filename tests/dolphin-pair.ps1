param([string]$Exe="build/Nds/PokeRNGPilot.exe",[string]$Code="GC6J")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd\dist"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$p=[Activator]::CreateInstance($a.GetType("Pilot"))
$t=$a.GetType("Pilot+PairWindow")
$proc=[Func[Diagnostics.Process]]{[Diagnostics.Process]::GetCurrentProcess()}
$w=$t.GetConstructors($f)[0].Invoke(@($p,$Code,"test",$null,$proc))
function Read-PairField($name){$t.GetField($name,$f).GetValue($w)}
function Set-PairField($name,$value){$t.GetField($name,$f).SetValue($w,$value)}
$dir=Join-Path $env:TEMP ([guid]::NewGuid().ToString())
[void](New-Item -Type Directory -Path $dir)
Set-PairField setting "$dir/offset.txt"
Set-PairField dir $dir
(Read-PairField seed).Text="6646A26F"
(Read-PairField first).Value=20023
(Read-PairField count).Value=1
$t.GetMethod("Generate",$f).Invoke($w,@($false))
$s=Read-PairField Steps
$s.Opacity=0
$w.Opacity=0
$w.Show();$s.Show()
(Read-PairField offset).Value=0
function Send-Frame([int]$phase,[uint32]$trainer){
 $file="$dir/frame"
 [IO.File]::WriteAllText($file,"D5856E03 7509 10869 $Code $phase 10974 0 0 0 16173 -1`n$trainer`n")
 Set-PairField last ([datetime]::MinValue)
 $t.GetMethod("Poll",$f).Invoke($w,@())
}
$goal=(Read-PairField rows)[1]
Send-Frame 0 $goal
if((Read-PairField generated) -or (Read-PairField live).Text.Contains("已命中")){throw "stale match"}
$t.GetMethod("Submit",$f).Invoke($w,@())
if(!(Read-PairField status).Text.Contains("解除暂停") -or (Read-PairField live).Text.Contains("超出")){throw (Read-PairField status).Text}
Remove-Item -LiteralPath "$dir/request"
foreach($phase in 1,3,6,7){
 Send-Frame $phase 2211812824
 if((Read-PairField generated) -or (Read-PairField live).Text -match "不匹配|TID [0-9]|已命中"){throw (Read-PairField live).Text}
}
Send-Frame 4 $goal
if(!(Read-PairField generated) -or (Read-PairField Working)){throw (Read-PairField live).Text}
Send-Frame 0 $goal
if((Read-PairField generated)){throw "old verification survived reset"}
if($Code -eq "GC6J"){
 if(!(Read-PairField predict).Checked){throw "prediction not enabled"}
 (Read-PairField seed).Text="CED55FD9"
 (Read-PairField ft).Checked=$true
 (Read-PairField tid).Value=59476
 (Read-PairField first).Value=0
 (Read-PairField count).Value=10000
 $t.GetMethod("Generate",$f).Invoke($w,@($false))
 if((Read-PairField rows)[0] -ne 5119 -or (Read-PairField rows)[1] -ne 2923030612 -or (Read-PairField inputs)[0] -ne 1197430009){throw "wrong predicted seed"}
 $t.GetMethod("Submit",$f).Invoke($w,@())
 if((Get-Content "$dir/request") -notmatch ' 1 79$'){throw "missing model"}
 Remove-Item -LiteralPath "$dir/request"
 Send-Frame 4 2923030612
 if(!(Read-PairField generated) -or (Read-PairField offset).Enabled){throw "predicted match"}
 Send-Frame 0 0
 (Read-PairField fs).Checked=$true
 (Read-PairField sid).Value=54204
 $t.GetMethod("Generate",$f).Invoke($w,@($false))
 if((Read-PairField grid).RowCount -ne 0){throw "unreachable ID"}
 (Read-PairField predict).Checked=$false
 if((Read-PairField rows)[0] -ne 1399){throw "raw ID"}
 (Read-PairField fs).Checked=$false
 (Read-PairField seed).Text="6646A26F"
 (Read-PairField count).Value=1
 (Read-PairField first).Value=1426
 (Read-PairField ft).Checked=$true
 (Read-PairField tid).Value=31463
 $t.GetMethod("Generate",$f).Invoke($w,@($false))
 $t.GetMethod("Submit",$f).Invoke($w,@())
 if((Get-Content "$dir/request") -notmatch ' 1$'){throw "TID fallback missing"}
 Remove-Item -LiteralPath "$dir/request"
 # Replay an actual Dolphin hit beyond the one-row search page.
 [IO.File]::WriteAllText("$dir/frame","24526431 19618 11316 GC6J 4 1115 1115 1 0 0 1 2 2647073990 2046851815`n2046851815`n")
 Set-PairField last ([datetime]::MinValue)
 $t.GetMethod("Poll",$f).Invoke($w,@())
 if(!(Read-PairField generated) -or (Read-PairField Working) -or (Read-PairField rows)[3] -ne 1873 -or (Read-PairField target).Text -notmatch '31232'){throw "fallback not selected"}
 Send-Frame 0 0
 (Read-PairField fs).Checked=$true
 (Read-PairField sid).Value=59025
 $t.GetMethod("Generate",$f).Invoke($w,@($false))
 $t.GetMethod("Submit",$f).Invoke($w,@())
 if(((Get-Content "$dir/request") -split " ").Count -ne 5){throw "locked SID changed"}
 Remove-Item -LiteralPath "$dir/request"
 Send-Frame -8 0
}
$s.Dispose();$w.Dispose();$p.Dispose()
foreach($item in "frame","offset.txt"){if(Test-Path "$dir/$item"){Remove-Item -LiteralPath "$dir/$item"}}
[IO.Directory]::Delete($dir)
Write-Output "$Code ID and pause checks OK"
