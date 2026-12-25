$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$a=[Reflection.Assembly]::LoadFile((Resolve-Path dist/PokeRNGPilot.exe).Path)
$t=$a.GetType('Pilot+StepRail')
$f=[Reflection.BindingFlags]'Instance,NonPublic,Public'
foreach($en in $false,$true){
 $a.GetType('UI').GetField('English',[Reflection.BindingFlags]'NonPublic,Static').SetValue($null,$en)
 foreach($count in 2,3,4){
  $hostForm=New-Object Windows.Forms.Form
  try{
   $hostForm.ShowInTaskbar=$false
   $hostForm.Show()
   $names=[string[]](1..$count)
   $rail=$t.GetConstructors($f)[0].Invoke(@($hostForm.PSObject.BaseObject,'BPEJ',$names))
   $rail.SetBounds(10,12,190,34)
   $split=$t.GetField('split',$f).GetValue($rail)
   foreach($width in 290,360,305){
    $hostForm.ClientSize=New-Object Drawing.Size($width,420)
    $t.GetMethod('ParametersAt',$f).Invoke($rail,@(146))
    if(!$split.Visible -or $split.Left -ne 0 -or $split.Right -ne $width -or $split.Top -ne 144 -or $split.Bottom -gt 150){throw "Section divider $($split.Bounds)"}
   }
   $rail.Index=1
   $t.GetMethod('Toggle',$f).Invoke($rail,@())
   $list=$t.GetField('list',$f).GetValue($rail)
   $detail=$t.GetField('detail',$f).GetValue($rail)
   for($i=0;$i -lt $count;$i++){
    $click=New-Object Windows.Forms.MouseEventArgs('Left',1,55,(54+36*$i),0)
    $list.GetType().GetMethod('OnMouseClick',$f).Invoke($list,@($click.PSObject.BaseObject))
    [Windows.Forms.Application]::DoEvents()
    if(!$detail.Visible -or !$detail.Text -or $detail.Bottom -gt $list.Height -or $rail.Index -ne 1 -or $detail.AccessibleName -ne $names[$i]){throw "Preview $i $($detail.Text) $($list.Size) $($detail.Bounds)"}
   }
   $list.GetType().GetMethod('OnMouseClick',$f).Invoke($list,@($click.PSObject.BaseObject))
   if($detail.Visible){throw 'Collapse failed'}
  }finally{$hostForm.Dispose()}
 }
}
'Step previews passed'
