param([switch]$PartyRecord)
# The source battery is always read-only.
$ErrorActionPreference='Stop'
$path=Resolve-Path 'work/pansage/before-gift.sav.bak'
if((Get-FileHash $path).Hash -ne '663f5ea4d71eb3d5c98bccccf3c27138b730a672cb999668ac1cff68443df98c'){
    throw 'Unexpected test battery'
}
$raw=[IO.File]::ReadAllBytes($path)
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path 'build/nds-lab/RouteMuseum.exe').Path)
$reader=$assembly.GetType('PartyReader',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$start=0x400+20*136
$record=[byte[]]$raw[$start..($start+135)]
if(!$reader.GetMethod('DecodeStored',$flags).Invoke($null,@($record,$false,32))){
    throw 'Invalid stored member'
}
$order=(([BitConverter]::ToUInt32($record,0) -shr 13) -band 31)%24
$layout=$reader.GetField('Blocks',$flags).GetValue($null)[$order]
$species=[BitConverter]::ToUInt16($record,(8+32*$layout.IndexOf('A')))
$fateful=$record[8+32*$layout.IndexOf('B')+24] -band 1
$location=[BitConverter]::ToUInt16($record,(8+32*$layout.IndexOf('D')+24))
if($species -ne 251 -or !$fateful -or $location -ne 30010){ throw 'Unused event Celebi missing' }
if($raw[0x18e04] -ne 5 -or [BitConverter]::ToUInt16($raw,0x18410) -ne 4 -or
    ![BitConverter]::ToUInt16($raw,0x18412)){ throw 'Expected five party members and a Poke Ball' }
if(!$PartyRecord){
    'Box 1 slot 21 contains unused event Celebi. One free party slot and Poke Ball verified.'
    return
}
# Retain the entire stored record. Rebuild the party-only stats for this
# level 50 Modest Celebi, with base 100 in all six stats.
$a=8+32*$layout.IndexOf('A')
$b=8+32*$layout.IndexOf('B')
if([BitConverter]::ToUInt32($record,($a+8)) -ne 117360 -or $record[$b+25] -ne 15){
    throw 'Unexpected experience or nature'
}
$member=[byte[]]::new(220)
[Array]::Copy($raw,$start,$member,0,136)
$member[140]=50
$ivs=[BitConverter]::ToUInt32($record,($b+16))
foreach($i in 0..5){
    $iv=($ivs -shr (5*$i)) -band 31
    $ev=$record[$a+16+$i] -shr 2
    $value=((200+$iv+$ev) -shr 1)+5
    if($i -eq 0){ $value+=55; $member[142]=$value }
    if($i -eq 1){ $value=[Math]::Floor($value*9/10) }
    if($i -eq 4){ $value=[Math]::Floor($value*11/10) }
    $member[144+2*$i]=$value
}
[void]$reader.GetMethod('Words',$flags).Invoke($null,@($member,136,84,[BitConverter]::ToUInt32($member,0)))
$check=$reader.GetMethod('Member',$flags).Invoke($null,@($member,0,5,$false))
if(!$check.StartsWith('251 ') -or $check.Split()[2] -ne '50'){ throw 'Invalid party data' }
[Convert]::ToBase64String($member)
