param([string]$Exe="build/Nds/PokeRNGPilot.exe")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$env:PATH="$pwd\dist;"+$env:PATH
[Environment]::CurrentDirectory="$pwd"
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$f=[Reflection.BindingFlags]"Instance,NonPublic,Public"
$t=$a.GetType("Pilot")
$p=[Activator]::CreateInstance($t)
$t.GetField('romCode',$f).SetValue($p,'AXVJ')
$t.GetMethod('BuildStarter',$f).Invoke($p,$null)
$w=$t.GetField('starterWindow',$f).GetValue($p)
$grid=$w.Controls | Where-Object {$_ -is [Windows.Forms.ListView]}
$w.ShowInTaskbar=$false
$w.Opacity=0
$w.Show()
$row=[Windows.Forms.ListViewItem]::new([string[]]@('DC299E9F','1E9A7A07','Jolly','F','Square','30','31','31','30','31','31','2','Grass'))
$row.Tag=[Convert]::ToUInt32('DC299E9F',16)
[void]$grid.Items.Add($row)
$row.Selected=$true
try{
 $grid.GetType().GetMethod('OnDoubleClick',$f).Invoke($grid,@([EventArgs]::Empty))
 $tools=$t.GetField('staticTools',$f).GetValue($p)
 $panel=$tools.Controls['RtcStep']
 if(!$panel.Visible -or $panel.Controls['Origins'].SelectedItems[0].Text -ne 'C8D0'){throw 'RTC step missing'}
 $text=$panel.Controls | ForEach-Object {$_.Text}
 if($panel.Controls['Origins'].SelectedItems[0].SubItems[1].Text -ne '111,405' -or "$text" -notmatch '2000-02-04   10:30'){throw "RTC row: $text"}
 # Simulate a mismatched RTC boot, then a valid retry. Do not touch the user's emulator.
 $pending=$panel.GetType().GetField('pending',$f)
 $pending.SetValue($panel,$true)
 $t.GetField('nativeFrame',$f).SetValue($p,[uint32]5)
 $panel.Check()
 if(!$panel.Visible -or $pending.GetValue($panel)){throw 'Wrong seed advanced to wait'}
 $t.GetField('data',$f).GetValue($p)[0]=[uint32]0xc8d0
 $pending.SetValue($panel,$true)
 $panel.Check()
 if($panel.Visible -or $t.GetField('guidePage',$f).GetValue($p) -ne 1){throw 'RTC did not advance to wait'}
 if($w.Controls['Seed'].Text -ne '0000C8D0' -or $w.Controls['InitialAdvances'].Value -ne 111405 -or $grid.SelectedItems[0].SubItems[1].Text -ne '1E9A7A07'){throw 'Transfer failed'}
 $pics=$tools.Controls | ForEach-Object {$_.Controls} | Where-Object {$_ -is [Windows.Forms.PictureBox] -and $_.Visible}
 if(!$pics -or !$pics.Image){throw 'Missing waiting image'}
 $advance=$t.GetMethod('AdvanceSeed',[Reflection.BindingFlags]'Static,NonPublic')
 $target=$advance.Invoke($null,@([uint32]0xc8d0,[uint32]111405))
 if($target -ne $row.Tag){throw 'Incorrect target'}
 $method=$t.GetMethod('MethodOne',[Reflection.BindingFlags]'Static,NonPublic')
 $argsForMethod=[object[]]@($target,$null)
 if($method.Invoke($null,$argsForMethod) -ne 0x1e9a7a07 -or $argsForMethod[1] -ne '30/31/31/30/31/31'){throw 'PID or IV mismatch'}
 "AXVJ C8D0 111405 RTC, PID, IVs and waiting screen OK"
}finally{$w.Dispose();$p.Dispose()}
