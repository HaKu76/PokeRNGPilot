$ErrorActionPreference="Stop"
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd/build/Nds;$pwd/dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType("Pilot")
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$static=[Reflection.BindingFlags]"Static,NonPublic,Public"
$parse=$t.GetMethod("ParseGameWindow",$static)
foreach($v in "18446744073212402534","-497149082","660608","0","bad"){
 $h=$parse.Invoke($null,@($v))
 if($h.ToInt64() -ne @{"18446744073212402534"=-497149082;"-497149082"=-497149082;"660608"=660608;"0"=0;"bad"=0}[$v]){throw "Bad HWND $v $h"}
}
$dir=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
[void][IO.Directory]::CreateDirectory($dir)
$p=[Activator]::CreateInstance($t)
function Set-FieldValue($name,$v){$t.GetField($name,$f).SetValue($p,$v)}
function Get-FrameBounds($form){$t.GetMethod("PhysicalFrame",$static).Invoke($null,@($form.PSObject.BaseObject))}
function New-AnchorWindow {
 $form=New-Object Windows.Forms.Form
 $form.Opacity=0
 $form.ShowInTaskbar=$false
 $form.ClientSize=New-Object Drawing.Size(240,160)
 $form.Show()
 [IO.File]::WriteAllText("$dir/window",$form.Handle.ToInt64().ToString())
 return $form
}
Set-FieldValue native ([Diagnostics.Process]::GetCurrentProcess())
Set-FieldValue bridgeDir $dir
Set-FieldValue loaded $true
try{
 foreach($id in "AXVJ","AXPE","BPEJ","BPRE","BPGJ"){
  Set-FieldValue romCode $id
  foreach($kind in "capture","wild","egg"){
   $battle=$kind -eq "capture"
   $name=if($battle){"battle"}else{"field"}
   $class=if($battle){"Pilot+BattleWindow"}else{"Pilot+FieldWindow"}
   $ctor=$a.GetType($class).GetConstructors($f)[0]
   $game=New-AnchorWindow
   if($battle){$w=$ctor.Invoke(@($p,$false))}else{$w=$ctor.Invoke(@($p,($kind -eq "egg"),$null,$null))}
   Set-FieldValue $name $w
   $tools=$w.GetType().GetField("Steps",$f).GetValue($w)
   $w.Opacity=$tools.Opacity=0
   $w.Show();$tools.Show($w)
   foreach($first in $true,$false){
    if(!$first){$game.Dispose();$game=New-AnchorWindow}
    $tools.Location=New-Object Drawing.Point(10,-50)
    $t.GetMethod("LocateGameWindow",$f).Invoke($p,@())
    $t.GetMethod("AlignNative",$f).Invoke($p,@())
    $g=Get-FrameBounds $game
    $b=Get-FrameBounds $w
    $c=Get-FrameBounds $tools
    if([Math]::Abs($g.Right-$b.Left) -gt 1 -or [Math]::Abs($b.Right-$c.Left) -gt 1 -or [Math]::Abs($c.Top-$g.Top) -gt 1 -or [Math]::Abs($b.Top-$g.Top) -gt 1){throw "$id $kind $first $g $b $c"}
   }
   $w.Dispose();$game.Dispose();Set-FieldValue $name $null
  }
  Write-Output "$id docking OK"
 }
}finally{
 if($game){$game.Dispose()}
 if($w){$w.Dispose()}
 if(Test-Path "$dir/window"){Remove-Item -LiteralPath "$dir/window"}
 [IO.Directory]::Delete($dir)
}
