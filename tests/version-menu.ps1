$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[Environment]::CurrentDirectory="$PWD"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path build/Nds/PokeRNGPilot.exe).Path)
$t=$a.GetType("Library")
$f=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$p=[Activator]::CreateInstance($t)
try{
$p.StartPosition="Manual";$p.Location=New-Object Drawing.Point -15000,-15000;$p.ShowInTaskbar=$false;$p.Show()
$v=$t.GetField("variants",$f).GetValue($p)
$v.Clear()
foreach($key in "AXVJ","AXVE","AXVS","AXVD","AXVF","AXVI"){
 $v.Add($key)
 $t.GetField("codes",$f).GetValue($p)[$key]=$key
 $t.GetField("revisions",$f).GetValue($p)[$key]=1
}
$t.GetField("variantIndex",$f).SetValue($p,0)
$b=$t.GetField("version",$f).GetValue($p)
$m=$t.GetMethod("CreateVersionMenu",$f).Invoke($p,$null)
$m.PerformLayout()

try{
 if($m.Width -ne $b.Width -or $m.ShowItemToolTips -or $m.ShowCheckMargin){throw "Version menu geometry"}
 foreach($item in $m.Items){
  if($item.Bounds.Left -ne 0 -or $item.Width -ne $b.Width){throw "Misaligned row"}
 }
 if(!$m.Items[0].Checked -or $m.Items[1].Checked){throw "Version check"}
 $m.Items[2].Select()
 if(!$m.Items[2].Selected){throw "Version navigation"}
}finally{$m.Dispose()}
}finally{$p.Dispose()}
'Version menu OK'
