$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$a=[Reflection.Assembly]::LoadFrom("$pwd/dist/PokeRNGPilot.exe")
$m=$a.GetType('ResultExport').GetMethod('Write',[Reflection.BindingFlags]'Static,NonPublic')
$g=[Windows.Forms.DataGridView]::new()
$l=[Windows.Forms.ListView]::new()
try {
 $g.AllowUserToAddRows=$false
 $l.View='Details'
 foreach($name in 'PID','TID','Hidden'){
  [void]$g.Columns.Add($name,$name)
  [void]$l.Columns.Add($name,85)
 }
 $l.Columns[2].Width=0
 $g.Columns[2].Visible=$false
 $vals=[string[]]@('a,"b','00001','skip')
 [void]$l.Items.Add([Windows.Forms.ListViewItem]::new($vals))
 $g.VirtualMode=$true
 $g.add_CellValueNeeded({param($o,$e) $e.Value=$vals[$e.ColumnIndex]})
 $g.RowCount=2
 foreach($c in $g,$l){
  foreach($csv in $true,$false){
   $w=[IO.StringWriter]::new()
   $m.Invoke($null,@($c,$w,$csv))
   $value=$w.ToString()
   $expected=if($csv){'"a,""b","00001"'}else{'a,"b'+"`t00001"}
   if(!$value.Contains($expected) -or $value.Contains('skip')){throw $value}
  }
 }
 'Export OK'
}finally{$g.Dispose();$l.Dispose()}
$pilot=[Activator]::CreateInstance($a.GetType('Pilot'))
$calc=[Activator]::CreateInstance($a.GetType('Pilot+Calculator'),@($pilot))
try {
 $grid=$calc.GetType().GetField('grid',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($calc)
 $menu=$grid.ContextMenuStrip
 if($menu.Items.Count -ne 3 -or $menu.Items[0] -isnot [Windows.Forms.ToolStripMenuItem] -or
    $menu.Items[1].Text -notmatch 'CSV' -or $menu.Items[2].Text -notmatch 'TXT'){throw 'Expected three consecutive actions without a separator'}
 'TID/SID menu OK'
}finally{$calc.Dispose();$pilot.Dispose()}
