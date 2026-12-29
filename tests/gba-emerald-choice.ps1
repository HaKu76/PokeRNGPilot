param([switch]$English,[string]$Exe='build/Nds/PokeRNGPilot.exe')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$sf=[Reflection.BindingFlags]"Static,NonPublic"
$a.GetType("UI").GetField("English",$sf).SetValue($null,$English.IsPresent)
$t=$a.GetType("Pilot")
$p=[Activator]::CreateInstance($t)
$t.GetField('romCode',$f).SetValue($p,'BPEJ')
$library=$a.GetType('Library')
$gameLibrary=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($library)
$library.GetField('pilot',$f).SetValue($gameLibrary,$p)
$rom="fixture.gba"
$codes=[Collections.Generic.Dictionary[string,string]]::new()
$codes.Add($rom,'BPEJ')
$library.GetField('codes',$f).SetValue($gameLibrary,$codes)
$t.GetField('Home',$f).SetValue($p,$gameLibrary)
$t.GetField('staticPath',$f).SetValue($p,$rom)
$t.GetMethod('BuildStarter' ,$f).Invoke($p,$null)
$w=$t.GetField('starterWindow',$f).GetValue($p)
$w.Opacity=0;$w.ShowInTaskbar=$false;$w.Show()
$grid=$w.Controls|Where-Object {$_ -is [Windows.Forms.ListView]}

try {
 $w.Width=$w.MinimumSize.Width
 $tools=$t.GetField('staticTools',$f).GetValue($p)
 $tools.Opacity=0;$tools.ShowInTaskbar=$false;$tools.Show()
 $paint=$tools.Controls.Find('UsePainting',$true)[0]
 if($paint.Visible){throw 'Starter offered painting'}
 $panel=$tools.Controls['SeedStep']
 $cat=$w.Controls['Category']
 $mon=$w.Controls['Species']
 $volt=@('霹雳电球','Voltorb')[[int]$English.IsPresent]
 $cat.SelectedIndex=$cat.FindStringExact($volt)
 if($cat.SelectedIndex -lt 0 -or $mon.Items.Count -ne 3){throw 'Voltorb category'}
 foreach($site in 1..3){
  $mon.SelectedIndex=$site-1
  $t.GetField('latestGbaReport',$f).SetValue($p,[string[]]@('painting-repel 250',"voltorb-ready $site"))
  if(!$t.GetProperty('VoltorbTrip',$f).GetValue($p)){throw "Wrong route $site"}
  if($t.GetProperty('VoltorbSteps',$f).GetValue($p) -ne @(177,184,210)[$site-1]){throw 'Repel steps'}
  $file=$t.GetMethod('GuideFile',$sf).Invoke($null,@('BPEJ',$mon.SelectedItem))
  if([IO.Path]::GetFileName($file) -ne @('2-100.png','2-100-2.png','2-100-3.png')[$site-1]){throw "Wrong picture $file"}
  $t.GetField('latestGbaReport',$f).SetValue($p,[string[]]@("voltorb-gone $site"))
  if(!$t.GetProperty('VoltorbGone',$f).GetValue($p) -or $t.GetProperty('VoltorbTrip',$f).GetValue($p)){throw 'Encounter already cleared'}
 }
 $w.Controls['Category'].SelectedIndex=$w.Controls['Category'].FindString(@('定点','Stationary')[[int]$English.IsPresent])
 if($mon.FindString($volt) -ge 0){throw 'Duplicate Voltorb in Stationary'}
 $w.Controls['Species'].SelectedIndex=$w.Controls['Species'].FindString(@('变隐龙','Kecleon')[[int]$English.IsPresent])
 $t.GetField('latestGbaReport',$f).SetValue($p,[string[]]@('layout 36','player-tile 13 16 0','emerald-progress 1 1'))
 $t.GetField('refreshSeed',$f).GetValue($p).Invoke()
 if($paint.Visible){throw 'Bridge offered painting'}
 $row=[Windows.Forms.ListViewItem]::new([string[]]@('76DA0321','CBADD44D','Hardy','-','Star','30','31','30','19','31','30','2','Grass'))
 $row.Tag=[Convert]::ToUInt32('76DA0321',16)
 [void]$grid.Items.Add($row)
 $row.Selected=$true
 $grid.GetType().GetMethod('OnDoubleClick',$f).Invoke($grid,@([EventArgs]::Empty))
 if($panel.Visible -or $grid.SelectedItems[0].Tag -ne $row.Tag -or $t.GetField('guidePage',$f).GetValue($p) -ne 1){throw 'Bridge routing'}
 $t.GetField('latestGbaReport',$f).SetValue($p,[string[]]@('layout 35','emerald-progress 1 1'))
 $searchTab=$w.Controls|Where-Object {$_ -is [Windows.Forms.RadioButton] -and $_.Text -in '检索器','Searcher'}
 $searchTab.Checked=$true
 if($paint.Visible){throw 'Story Kecleon offered painting away from bridge'}
 $w.Controls['Category'].SelectedIndex=$w.Controls['Category'].FindStringExact(@('变隐龙','Kecleon')[[int]$English.IsPresent])
 if($w.Controls['Species'].Items.Count -ne 7){throw 'Missing Kecleon sites'}
 if(!$paint.Visible -or !$paint.Checked){throw 'Missing optional painting'}
 $paint.Checked=$true
 $copy=$row.Clone()
 [void]$grid.Items.Add($copy)
 $copy.Selected=$true
 $grid.GetType().GetMethod('OnDoubleClick',$f).Invoke($grid,@([EventArgs]::Empty))
 if(!$panel.Visible){throw 'Missing static painting'}
 $panel.Controls['Transfer'].PerformClick()
 if(!$paint.Visible){throw 'Cannot undo static transfer'}
 $paint.Checked=$false
 if($panel.Visible -or $grid.SelectedItems[0].Tag -ne $row.Tag -or $t.GetField('guidePage',$f).GetValue($p) -ne 1){throw 'Static transfer stuck'}
 $t.GetMethod('OpenField',$f).Invoke($p,@($false))
 $wild=$t.GetField('field',$f).GetValue($p)
 $wt=$wild.GetType()

 $table=$wt.GetField('table',$f).GetValue($wild)
 $go=$wt.GetField('run',$f).GetValue($wild)
 $search=$wild.Controls|Where-Object {$_.GetType().Name -eq 'ModeButton' -and $_.Text -in '检索器','Searcher'}
 $search.PerformClick()
 $bounds=$wt.GetField('bounds',$f).GetValue($wild)
 foreach($k in 0..5){$bounds[0,$k].Value=29}
 $wt.GetField('generate',$f).GetValue($wild).PerformClick()
 $deadline=[datetime]::Now.AddSeconds(10)
 while(!$wild.Enabled -and [datetime]::Now -lt $deadline){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15}

 if(!$table.RowCount){throw 'Empty wild search'}
 $paint=$wt.GetField('Steps',$f).GetValue($wild).Controls['UsePainting']
 if(!$paint.Visible -or !$paint.Checked){throw 'Wild painting choice'}
 $paint.Checked=$true
 $go.PerformClick()
 $rtc=$wt.GetField('rtc',$f).GetValue($wild)
 if(!$rtc.Visible){throw 'Missing wild painting'}
 $pidBefore=$wt.GetField('data',$f).GetValue($wild)[$wt.GetProperty('Selected',$f).GetValue($wild)+1]
 $rtc.Controls['Transfer'].PerformClick()
 if(!$paint.Visible -or $table.RowCount -ne 1){throw 'Wild transfer lost'}
 $paint.Checked=$false
 if($rtc.Visible -or $table.RowCount -ne 1 -or $pidBefore -ne $wt.GetField('data',$f).GetValue($wild)[1]){throw "Wild target lost $pidBefore $($table.RowCount)"}
 $search.PerformClick()
 if(!$table.RowCount -or $paint.Checked){throw 'Wild search not restored'}
 $go.PerformClick()
 if($rtc.Visible -or $table.RowCount -ne 1 -or $pidBefore -ne $wt.GetField('data',$f).GetValue($wild)[1]){throw 'Direct wild target lost'}
 $t.GetField('latestGbaReport',$f).SetValue($p,[string[]]@('layout 35','emerald-progress 0 0'))
 $search.PerformClick()
 if($paint.Visible){throw 'Wild painting before Lilycove'}
 'Emerald routing OK'
}finally{if($wild){$wild.Dispose()};$w.Dispose()}
