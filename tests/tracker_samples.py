"""Optional read-only checks on melonDS snapshots and CRC-valid local saves.

Run from the project root. No ROM, state, trainer identity or save data is
copied to the test tree. Empty slots and unsupported layouts are not passes.
"""
from binascii import crc_hqx
from pathlib import Path
import re
from tracker_reader import reader
import subprocess
import struct
import sys
from collections import Counter, defaultdict

checked_fields = Counter()
nonzero_fields = defaultdict(set)

def word(data, at):
    return struct.unpack_from("<H", data, at)[0]

def number(data, at):
    return struct.unpack_from("<I", data, at)[0]

def dex(data, at, size):
    return int.from_bytes(data[at:at+size], "little")

GAME_CODE = re.compile(r'(?:ADA|APA|CPU|IPK|IPG|IRB|IRA|IRE|IRD)[JEFIDSK]')

def game(path):
    match = GAME_CODE.search(path.name.upper())
    if not re.fullmatch(r'\.ml[0-9]+', path.suffix.lower()):
        return match[0] if match else ''
    # The RAM header identifies the actual game even when the snapshot was
    # renamed. IPKJ and IPGJ share the party pointer, so an apparently valid
    # team or record checksum cannot distinguish HeartGold from SoulSilver.
    with path.open('rb') as file:
        header = file.read(36)
        if header[:6] != b'MELN\r\0' or header[16:20] != b'NDSG':
            return ''
        file.seek(36+0x3ffe0c)
        code = file.read(4).decode('ascii', errors='replace')
    if not GAME_CODE.fullmatch(code):
        return ''
    if match and match[0] != code:
        raise AssertionError(f"Snapshot game mismatch: filename {match[0]}, RAM {code}")
    return code

def check(path, method, offset, expected):
    code = game(path)[:3]
    result = subprocess.run([reader(), method, path.resolve(), str(offset),
                             str(code in ("IPK","IPG","IRE","IRD")), str(code == "CPU")],
                            text=True, stdout=subprocess.PIPE, check=True)
    parts = result.stdout.strip().split()[1:]
    if len(parts) != len(expected):
        raise AssertionError(f"{game(path)} {method}: expected {len(expected)} fields, got {len(parts)}")
    for i, value in enumerate(expected):
        if value is not None and parts[i] != str(value):
            raise AssertionError(f"{game(path)} {method}: mismatched field {i}")
    checked_fields[game(path)] += len(expected)
    nonzero_fields[game(path),method].update(i for i,value in enumerate(expected) if value)

def dp(data):
    stats = struct.unpack_from("<44I", data, 0x5f08)
    seen = dex(data, 0x1320, 62) & ((1 << 493)-1)
    caught = dex(data, 0x12e0, 62) & ((1 << 493)-1)
    return [stats[i] for i in (0,5,3,7,8,10,12)] + [
        word(data,0x86)*3600+data[0x88]*60+data[0x89], number(data,0x78),
        data[0x7e].bit_count(), seen.bit_count(), caught.bit_count()] + [
        stats[i] for i in (20,21,22,25,26,27)] + [
        word(data,0x5fb8+2*(i-44)) for i in (46,63,64,65,66)] + [
        stats[23],stats[28],word(data,0x5fb8+2*(67-44)),stats[19],stats[24]]

def records4(block, hg):
    # GameRecords (Platinum) and GameStats (HGSS) keep one or two
    # movement counters before the packed section. Check its byte sum
    # before using any field as a reference for the desktop reader.
    start,plain,width = (0x4b3c,8,72) if hg else (0x61b0,4,71)
    body = start+plain
    seed = number(block,body+436)
    decoded = bytearray()
    for stored in struct.unpack_from('<218H',block,body):
        seed=(seed*0x41c64e6d+0x6073)&0xffffffff
        decoded.extend(struct.pack('<H',stored^(seed>>16)))
    if sum(decoded)&65535 != word(block,body+436) or decoded[-2:]!=b'\0\0':
        raise AssertionError('Invalid Gen IV statistics block')
    fields=struct.unpack_from(f'<{width}I76H',block[start:body]+decoded)
    if hg:
        main=[2,0,1,8,9,10,11,12,20,22,23,30,25,27,28,36,41,46,59,69,70,5,21,26]
        extra=[24,29,42,50,51,74,77,79,80,*range(91,102),115,116,120]
    else:
        main=[1,0,4,7,8,9,10,11,19,21,22,29,24,26,27,35,40,45,58,68,69,12,15,60]
        extra=[41,47,48,49,52,53,54,56,57,61,62,63,64,65,70,73,76,78,79,
               *range(90,101),114,115,116,117,20,25,23,28]
    return [fields[i] for i in main+extra]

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
    records=(number(data,0x1da00),*struct.unpack('<70I96H',raw))
    # Native record IDs verified by the game functions in tracker_records5.py.
    basic=[1,0,*range(4,20),21,22,24,28,33,34]
    extra=[2,3,23,25,26,27,29,30,31,32,*range(36,40),*range(42,53),
           *range(71,83),*range(85,91),*range(112,122),*range(123,132)]
    expected.extend(0 if not sequel and (49 <= i <= 52 or i >= 127) else records[i]
                    for i in basic+extra)
    check(path,'Stats5',base+0x18e08,expected)
    return 1

def gen4(path, block, base, code):
    pt=code.startswith('CPU')
    team=base+(0xa0 if pt else 0x98)
    trainer4(path,code,team,block)
    if pt or code.startswith('IP'):
        check(path,'Records4',team,records4(block,not pt))
    else:
        check(path,'RecordsDP',team,dp(block))

def verify(path):
    code=game(path)
    snapshot=re.fullmatch(r'\.ml[0-9]+',path.suffix.lower())
    if not code or not (snapshot or path.suffix.lower() in ('.sav','.dsv')):
        return 0
    data=path.read_bytes()
    if path.suffix.lower()=='.dsv':
        # DeSmuME appends metadata after the cartridge save. Keep file
        # offsets unchanged for the independent PartyReader comparison.
        if len(data)!=0x80000+122 or not data.endswith(b'|-DESMUME SAVE-|'):
            return 0
        data=data[:0x80000]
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
        # Validate each copy independently. A mirror can be blank, damaged,
        # identical to the first copy, or from an earlier in-game save.
        size=0x26000 if sequel else 0x24000
        return sum(gen5(path,data[base:base+size],base,sequel)
                   for base in (0,size))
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
    for folder,pattern in (('saves','*.sav'),('saves','*.dsv'),('states','*.ml[0-9]*')):
        for path in (root/folder/'NDS').glob(pattern):
            count=verify(path)
            if count:
                print(folder, path.suffix, game(path), count)
                total+=count
    if not total:
        raise SystemExit("No supported local samples")
    print("Read-only statistical checks:",total)
    print("Compared fields:", sum(checked_fields.values()), dict(sorted(checked_fields.items())))
    for (code,method),positions in sorted(nonzero_fields.items()):
        print(code,method,"fields observed nonzero:",len(positions))
