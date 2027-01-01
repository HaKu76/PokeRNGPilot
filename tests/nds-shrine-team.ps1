param([ValidateSet('Black','White','Foreign','Raikou')][string]$Version)
$ErrorActionPreference='Stop'
$raw=[IO.File]::ReadAllBytes((Resolve-Path 'build/map377-summon.sav'))
$reader=[Reflection.Assembly]::LoadFrom((Resolve-Path 'build/nds-lab/RouteShrine.exe').Path).GetType('PartyReader',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$beast=$Version -eq 'Raikou'
$slots=if($beast){, @(21)}else{18,19}
$team=[byte[]]::new(220*$slots.Count)
for($i=0;$i -lt $slots.Count;$i++){
    $start=0x400+$slots[$i]*136
    $member=[byte[]]::new(220)
    [Array]::Copy($raw,$start,$member,0,136)
    if(!$reader.GetMethod('DecodeStored',$flags).Invoke($null,@($member,$false,32))){throw 'Invalid box record'}
    $pidValue=[BitConverter]::ToUInt32($member,0)
    $layout=$reader.GetField('Blocks',$flags).GetValue($null)[(($pidValue -shr 13) -band 31)%24]
    $a=8+32*$layout.IndexOf('A')
    $b=8+32*$layout.IndexOf('B')
    $d=8+32*$layout.IndexOf('D')
    $dex=if($beast){243}else{641+$i}
    $stats=if($beast){90,85,75,115,115,100}else{79,115,70,111,125,80}
    if([BitConverter]::ToUInt16($member,$a) -ne $dex -or [BitConverter]::ToUInt32($member,($a+8)) -ne 1250000){throw 'Unexpected box member'}
    if($beast){
        if([BitConverter]::ToUInt16($member,($d+24)) -ne 30001){throw 'Unexpected source Raikou'}
        # Synthetic test prerequisite only. PKHeX Locations.Transfer4_CrownUnused.
        $member[$b+24]=$member[$b+24] -bor 1
        [BitConverter]::GetBytes([uint16]30012).CopyTo($member,($d+24))
    }
    # Match only the version-native member to the HAKU fixture.
    if($Version -eq @('Black','White')[$i]){
        [Array]::Copy($raw,0x19414,$member,($a+4),4)
        [Array]::Copy($raw,0x19404,$member,$d,16)
        $member[$d+28]=($member[$d+28] -band 127) -bor (($raw[0x19421] -band 1) -shl 7)
    }
    $sum=0
    for($j=8;$j -lt 136;$j+=2){$sum+=[BitConverter]::ToUInt16($member,$j)}
    [BitConverter]::GetBytes([uint16]($sum -band 65535)).CopyTo($member,6)
    $member[140]=100
    $ivs=[BitConverter]::ToUInt32($member,($b+16))
    $nature=$member[$b+25]
    foreach($j in 0..5){
        $value=2*$stats[$j]+(($ivs -shr (5*$j)) -band 31)+($member[$a+16+$j] -shr 2)+5
        if($j -eq 0){$value+=105;[BitConverter]::GetBytes([uint16]$value).CopyTo($member,142)}
        elseif($nature%5 -ne [Math]::Floor($nature/5)){
            if($j-1 -eq $nature%5){$value=[Math]::Floor($value*9/10)}
            if($j-1 -eq [Math]::Floor($nature/5)){$value=[Math]::Floor($value*11/10)}
        }
        [BitConverter]::GetBytes([uint16]$value).CopyTo($member,(144+2*$j))
    }
    $words=$reader.GetMethod('Words',$flags)
    [void]$words.Invoke($null,@($member,8,128,[uint32]($sum -band 65535)))
    [void]$words.Invoke($null,@($member,136,84,$pidValue))
    $check=$reader.GetMethod('Member',$flags).Invoke($null,@($member,0,5,$false))
    if(!$check.StartsWith(([string]$dex+' '))){throw 'Invalid party member'}
    $member.CopyTo($team,(220*$i))
}
[Convert]::ToBase64String($team)
