"""Optional read-only checks on melonDS snapshots and CRC-valid local saves.

Run from the project root. No ROM, state, trainer identity or save data is
copied to the test tree. Empty slots and unsupported layouts are not passes.
"""
from binascii import crc_hqx
from pathlib import Path
import json
import subprocess
import struct
import sys

def word(data, at):
    return struct.unpack_from("<H", data, at)[0]

def number(data, at):
    return struct.unpack_from("<I", data, at)[0]

def dex(data, at, size):
    return int.from_bytes(data[at:at+size], "little")

def check(path, method, offset, expected):
    # Pass the input path separately from the script. The program's reader
    # operates on a private byte array, never on the emulator process.
    request = json.dumps([str(path.resolve()), method, offset, expected, "IPKJ" in path.name, "CPUJ" in path.name])
    result = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", """
$ErrorActionPreference='Stop'
$r=ConvertFrom-Json ([Console]::ReadLine())
$a=[Reflection.Assembly]::LoadFile((Resolve-Path dist/PokeRNGPilot.exe).Path)
$m=$a.GetType('PartyReader').GetMethod($r[1],[Reflection.BindingFlags]'Static,NonPublic')
$b=[IO.File]::ReadAllBytes($r[0])
$v=@($b.PSObject.BaseObject,[int]$r[2])
if($r[1] -in 'Records4','Stats5'){$v+=[bool]$r[4]}
if($r[1] -eq 'Trainer4'){$v+=[bool]$r[5];$v+=[bool]$r[4]}
$row=$m.Invoke($null,$v)
if(!$row){exit 2}
$parts=if($r[1] -eq 'Trainer4'){@('trainer4')+$row}else{$row.Split(' ')}
for($i=0;$i -lt $r[3].Count;$i++){
 if($null -ne $r[3][$i] -and $parts[$i+1] -ne [string]$r[3][$i]){exit 3}
}
"""], input=request+"\n", text=True, capture_output=True)
    if result.returncode:
        raise AssertionError(f"{method} at {offset:x}: reader failed ({result.returncode})")

def dp(data):
    stats = struct.unpack_from("<44I", data, 0x5f08)
    seen = dex(data, 0x1320, 62) & ((1 << 493)-1)
    caught = dex(data, 0x12e0, 62) & ((1 << 493)-1)
    return [stats[i] for i in (0,5,3,7,8,10,12)] + [
        word(data,0x86)*3600+data[0x88]*60+data[0x89], number(data,0x78),
        data[0x7e].bit_count(), seen.bit_count(), caught.bit_count()]

def trainer4(path, code, base, data):
    trainer, dex_at, bp = {'CPUJ': (0x68,0x132c,0x7234), 'IPKJ': (0x64,0x12bc,0x5bb8)}.get(code,(0x64,0x12e0,0x65f8))
    badges = data[trainer+26].bit_count()
    if code == 'IPKJ':
        badges += data[trainer+31].bit_count()
    clock = word(data,trainer+34)*3600 + data[trainer+36]*60 + data[trainer+37]
    flags = [(dex(data,dex_at+i,62) & ((1<<493)-1)).bit_count() for i in (64,0)]
    check(path,'Trainer4',base,[clock,number(data,trainer+20),badges,*flags,word(data,bp)])

def verify(path):
    code = next((x for x in ('ADAJ','APAJ','CPUJ','IRBJ','IPKJ') if x in path.name), None)
    if not code:
        return 0
    data = path.read_bytes()
    if path.suffix == '.ml1':
        if code not in ('ADAJ','APAJ','IPKJ') or data[:6]!=b'MELN\r\0' or data[16:20]!=b'NDSG':
            return 0
        ram = data[36:36+0x400000]
        profile = code + ('*' if code!='IPKJ' and ram[0x3ffe6c]&15==12 else '')
        lines = Path("assets/ironmon/nds.txt").read_text().splitlines()
        ptr, delta = next(map(int,l.split()[1:3]) for l in lines if l.startswith(profile+' '))
        team = number(ram,ptr-0x2000000)-0x2000000+delta
        if not 0x98<=team<len(ram)-0xc100 or number(ram,team-8)!=6:
            return 0
        trainer4(path,code,36+team,ram[team-0x98:])
        if code=='IPKJ':
            start=team-0x98+0x4b3c
            check(path,'Records4',36+team,[None,number(ram,start),number(ram,start+4)])
        else:
            check(path,'RecordsDP',36+team,dp(ram[team-0x98:]))
        return 1
    if code=='IPKJ' or len(data)!=0x80000:
        return 0
    if code=='IRBJ':
        for at,length in ((0x19400,0x68),(0x21200,0xec),(0x21600,0x4d4)):
            if crc_hqx(data[at:at+length],65535)!=word(data,at+length+2):
                return 0
        clock=word(data,0x19424)*3600+data[0x19426]*60+data[0x19427]
        flags=[dex(data,0x21608+84*i,82)&((1<<649)-1) for i in range(5)]
        rare=flags[3]|flags[4]
        check(path,'Stats5',0x18e08,[clock,number(data,0x21200),data[0x21204].bit_count(),
              (flags[1]|flags[2]|rare).bit_count(),flags[0].bit_count(),rare.bit_count()])
        return 1
    total=0
    for base in (0,0x40000):
        block=data[base:base+(0xcf2c if code=='CPUJ' else 0xc100)]
        if crc_hqx(block[:-20],65535)!=word(block,len(block)-2):
            continue
        trainer4(path,code,base+(0xa0 if code=='CPUJ' else 0x98),block)
        if code=='CPUJ':
            # Plain first counter is the step count, even in a stored record.
            check(path,'Records4',base+0xa0,[None,number(block,0x61b0)])
        else:
            check(path,'RecordsDP',base+0x98,dp(block))
        total+=1
    return total

if __name__=='__main__':
    root=Path(sys.argv[1]) if len(sys.argv)>1 else Path("dist")
    total=0
    for folder,pattern in (('saves','*.sav'),('states','*.ml1')):
        for path in (root/folder/'NDS').glob(pattern):
            count=verify(path)
            if count:
                print(folder, next(x for x in ('ADAJ','APAJ','CPUJ','IRBJ','IPKJ') if x in path.name), count)
                total+=count
    if not total:
        raise SystemExit("No supported local samples")
    print("Read-only statistical checks:",total)
