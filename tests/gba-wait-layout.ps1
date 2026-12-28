param([switch]$English)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$env:PATH="$pwd/build/Nds;$pwd/dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$a.GetType("UI").GetField("English",[Reflection.BindingFlags]"NonPublic,Static").SetValue($null,$English.IsPresent)
$t=$a.GetType("Pilot")
$p=[Activator]::CreateInstance($t)
function Read-Prop($name){$t.GetField($name,$f).GetValue($p)}
function Set-Prop($name,$value){$t.GetField($name,$f).SetValue($p,$value)}
$clock=Read-Prop waitEstimate
if($clock.Sample(7924529,0) -ne '—' -or $clock.Sample(7923529,1000) -ne '2:12:04'){throw 'bad estimate'}
if($clock.Sample(8000000,1500) -ne '—'){throw 'rollback'}
Set-Prop romCode 'BPEJ'
Set-Prop native ([Diagnostics.Process]::GetCurrentProcess())
Set-Prop loaded $true
$t.GetMethod("OpenStarter",$f).Invoke($p,@())
$w=Read-Prop staticTools
$w.Opacity=0
(Read-Prop starterWindow).Opacity=0
$team=$t.GetField('team',$f).FieldType.GetConstructors($f)[0].Invoke(@('BPEJ'))
Set-Prop team $team
foreach($compact in $false,$true){
 if($compact){$w.Controls.Add($team);$team.Dock='Bottom'}
 (Read-Prop guideStep).Invoke(1)
 Set-Prop starterActive $true
 $activeButton=$w.Controls|Where-Object {$_ -is [Windows.Forms.Button] -and $_.Top -gt 300 -and $_.Visible}|Select-Object -First 1
 $activeButton.Text=if($English){"Stop and restore"}else{"停止并回退"}
 (Read-Prop monLine).Text='BPEJ    TID 59476    SID 63414'
 (Read-Prop liveLine).Text="Frame 171,173    RNG 130,799`nSeed 526FD575"
 (Read-Prop starterStatus).Text=""
 (Read-Prop starterStatus).Text=if($English){"Remaining 7,923,529 advances`nEst. wait 2:12:04    Muted"}else{"剩余 7,923,529 帧`n预计等待 2:12:04    已静音"}
 (Read-Prop layoutStatic).Invoke()
 $line=$w.Controls|Where-Object {$_.Text -match "^(Remaining|剩余)"}|Select-Object -First 1
 $run=$w.Controls|Where-Object {$_ -is [Windows.Forms.Button] -and $_.Top -gt 300 -and $_.Visible}|Select-Object -First 1
 if(!$line -or !$run -or $line.Bottom -gt $run.Top -or $line.Height -lt 2*$line.Font.Height){throw "Timing overlaps actions"}
 Write-Output "Timing clear: compact=$compact"
 $b=[Drawing.Bitmap]::new($w.Width,$w.Height)
 $w.DrawToBitmap($b,[Drawing.Rectangle]::new(0,0,$w.Width,$w.Height))
 $b.Save("$pwd/work/eta-$compact.png")
 $b.Dispose()
}
