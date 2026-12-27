"""Optional read-only checks on melonDS snapshots and CRC-valid local saves.

Run from the project root. No ROM, state, trainer identity or save data is
copied to the test tree. Empty slots and unsupported layouts are not passes.
"""
from binascii import crc_hqx
from pathlib import Path
import re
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

def game(path):
    match = re.search(r'(ADA|APA|CPU|IPK|IPG|IRB|IRA|IRE|IRD)[JEFIDSK]',path.name.upper())
    return match[0] if match else ''

def check(path, method, offset, expected):
    # Pass the input path separately from the script. The program's reader
    # operates on a private byte array, never on the emulator process.
    request = json.dumps([str(path.resolve()), method, offset, expected, game(path)[:3] in ("IPK","IPG","IRE","IRD"), game(path).startswith("CPU")])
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
if($r[1] -eq 'Stats5'){
 $extra=$a.GetType('PartyReader').GetMethod('Records5',[Reflection.BindingFlags]'Static,NonPublic')
 $record=$extra.Invoke($null,$v)
 if(!$record -or $record.Split(' ').Length -ne 87){exit 4}
 $row+=' '+$record.Substring(8)
}
$parts=if($r[1] -eq 'Trainer4'){@('trainer4')+$row}else{$row.Split(' ')}
for($i=0;$i -lt $r[3].Count;$i++){
 if($null -ne $r[3][$i] -and $parts[$i+1] -ne [string]$r[3][$i]){exit (10+$i)}
}
"""], input=request+"\n", text=True, capture_output=True)
    if result.returncode:
        if result.returncode >= 10:
            raise AssertionError(f"{game(path)} {method}: mismatched field {result.returncode-10}")
        raise AssertionError(f"{method} at {offset:x}: reader failed ({result.returncode})")

def dp(data):
    stats = struct.unpack_from("<44I", data, 0x5f08)
    seen = dex(data, 0x1320, 62) & ((1 << 493)-1)
    caught = dex(data, 0x12e0, 62) & ((1 << 493)-1)
    return [stats[i] for i in (0,5,3,7,8,10,12)] + [
        word(data,0x86)*3600+data[0x88]*60+data[0x89], number(data,0x78),
        data[0x7e].bit_count(), seen.bit_count(), caught.bit_count()]

def trainer4(path, code, base, data):
    hg = code[:3] in ('IPK','IPG')
    trainer,dex_at,bp = (0x64,0x12bc,0x5bb8) if hg else (0x68,0x132c,0x7234) if code.startswith('CPU') else (0x64,0x12e0,0x65f8)
    badges = data[trainer+26].bit_count()
    if hg:
        badges += data[trainer+31].bit_count()
    clock = word(data,trainer+34)*3600 + data[trainer+36]*60 + data[trainer+37]
    flags = [(dex(data,dex_at+i,62) & ((1<<493)-1)).bit_count() for i in (64,0)]
    check(path,'Trainer4',base,[clock,number(data,trainer+20),badges,*flags,word(data,bp)])

def gen5(path, data, base, sequel, snapshot=False):
    # PKHeX SaveBlockAccessor5BW/B2W2. Offsets are relative to save block 0.
    misc,book,subway,care = (0x21100,0x21400,0x21b00,0x20d00) if sequel else (0x21200,0x21600,0x21d00,0x20e00)
    if not snapshot:
        for at,length in ((0x19400,0xb0 if sequel else 0x68),(misc,0xf0 if sequel else 0xec),
                          (book,0x4dc if sequel else 0x4d4),(subway,0x1ac),(0x1da00,0x1e0),(care,0x1d4 if sequel else 0x1cc)):
            if crc_hqx(data[at:at+length],65535)!=word(data,at+length+2):
                return 0
    clock=word(data,0x19424)*3600+data[0x19426]*60+data[0x19427]
    flags=[dex(data,book+8+84*i,82)&((1<<649)-1) for i in range(5)]
    rare=flags[3]|flags[4]
    expected=[clock,number(data,misc),data[misc+4].bit_count(),
              (flags[1]|flags[2]|rare).bit_count(),flags[0].bit_count(),rare.bit_count(),word(data,subway)]
    for start in (subway+8,subway+26):
        expected.extend(word(data,start+2*i) for i in (0,1,2,3,5,6,7,8))
    for slot in (care,care+228):
        occupied=number(data,slot)
        expected.extend((occupied,number(data,slot+224) if occupied else 0))
    expected.append(data[care+456]&1)
    # Check the complete mixed-width block, independent of the display ordering.
    seed=number(data,0x1da00+476)
    raw=bytearray()
    for stored in struct.unpack_from('<236H',data,0x1da04):
        seed=(seed*0x41c64e6d+0x6073)&0xffffffff
        raw.extend(struct.pack('<H',stored^(seed>>16)))
    records=struct.unpack('<68I100H',raw)
    basic=[1,0,*range(4,22),23,27,32,33]
    known=[*range(34),*range(35,39),*range(41,52),*range(71,89),*range(110,120),*range(121,130)]
    expected.extend(0 if not sequel and (48 <= i <= 51 or i >= 125) else records[i]
                    for i in basic+[i for i in known if i not in basic])
    check(path,'Stats5',base+0x18e08,expected)
    return 1

def gen4(path, block, base, code):
    pt=code.startswith('CPU')
    team=base+(0xa0 if pt else 0x98)
    trainer4(path,code,team,block)
    if pt:
        check(path,'Records4',team,[None,number(block,0x61b0)])
    elif code.startswith('IP'):
        check(path,'Records4',team,[None,number(block,0x4b3c),number(block,0x4b40)])
    else:
        check(path,'RecordsDP',team,dp(block))

def verify(path):
    code=game(path)
    snapshot=re.fullmatch(r'\.ml[0-9]+',path.suffix.lower())
    if not code or not (snapshot or path.suffix.lower()=='.sav'):
        return 0
    data=path.read_bytes()
    pt,hg=code.startswith('CPU'),code.startswith('IP')
    sequel=code[:3] in ('IRE','IRD')
    if snapshot:
        if len(data)<36+0x400000 or data[:6]!=b'MELN\r\0' or data[16:20]!=b'NDSG':
            return 0
        ram=data[36:36+0x400000]
        profiles={v[0]:tuple(map(int,v[1:3])) for v in (line.split() for line in Path('assets/ironmon/nds.txt').read_text().splitlines()) if v}
        profile=code+'*' if code+'*' in profiles and ram[0x3ffe6c]&15==12 else code
        if profile not in profiles:
            return 0
        ptr,delta=profiles[profile]
        team=number(ram,ptr-0x2000000)-0x2000000+delta if ptr else delta-0x2000000
        if not 0xa0<=team<len(ram)-0xc100 or number(ram,team-8)!=6 or number(ram,team-4)>6:
            return 0
        # A new game may already have valid trainer data before receiving a starter.
        if code.startswith('IR'):
            base=team-0x18e08
            return gen5(path,ram[base:],36+base,sequel,True) if base>=0 else 0
        base=team-(0xa0 if pt else 0x98)
        gen4(path,ram[base:],36+base,code)
        return 1
    if len(data)!=0x80000:
        return 0
    if code.startswith('IR'):
        return gen5(path,data,0,sequel)
    total=0
    for base in (0,0x40000):
        block=data[base:base+(0xf628 if hg else 0xcf2c if pt else 0xc100)]
        if crc_hqx(block[:-(16 if hg else 20)],65535)!=word(block,len(block)-2):
            continue
        gen4(path,block,base,code)
        total+=1
    return total

if __name__=='__main__':
    root=Path(sys.argv[1]) if len(sys.argv)>1 else Path("dist")
    total=0
    for folder,pattern in (('saves','*.sav'),('states','*.ml[0-9]*')):
        for path in (root/folder/'NDS').glob(pattern):
            count=verify(path)
            if count:
                print(folder, game(path), count)
                total+=count
    if not total:
        raise SystemExit("No supported local samples")
    print("Read-only statistical checks:",total)
