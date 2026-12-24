"""Compare packaged GBA trainer rosters and profiles with each local ROM."""
from collections import defaultdict
import gzip
from pathlib import Path
import re
import struct
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"tools"))
from tracker_teams import assets, national, learned

def records(name, game):
    rows = defaultdict(list)
    for line in gzip.decompress((assets/f"{name}{game}.gz").read_bytes()).splitlines():
        tid, *values = map(int, line.split())
        rows[tid].append(values)
    return rows

def compare(data, code, base):
    game = code[:3]
    jp = code.endswith("J")
    stride = 32 if jp else 40
    starts = []
    for match in re.finditer(bytes.fromhex("21022d08490e1614"), data):
        ptr = struct.pack("<I", match.start()+0x8000000)
        pos = data.find(ptr*2)
        if pos >= 0:
            starts.append(pos)
    assert len(starts)==1,(code,starts)
    teams = records("teams",game)
    profiles = records("profiles",game)
    identities = {}
    for line in gzip.decompress((assets/f"identities{game}.gz").read_bytes()).splitlines():
        tid, flags, pic, gender = map(int,line.split(b"\t")[:4])
        identities[tid] = (flags,pic,gender)
    assert teams.keys()==profiles.keys()==identities.keys()
    assert all(0 < struct.unpack_from("<I",data,starts[0]+4*i)[0]-0x8000000 < len(data)
               for i,dex in enumerate(national) if dex)
    for tid, expected in teams.items():
        row = base+stride*tid
        flags = data[row]
        end = row+stride
        count = data[end-8]
        pos = struct.unpack_from("<I",data,end-4)[0]-0x8000000
        assert flags<=3 and 1<=count<=6 and 0<pos<len(data),(code,tid,hex(row))
        roster = []
        for _ in range(count):
            iv,level,mon,item = struct.unpack_from("<4H",data,pos)
            if flags&1:
                moves = struct.unpack_from("<4H",data,pos+6+(flags&2))
            else:
                ptr = struct.unpack_from("<I",data,starts[0]+4*mon)[0]
                moves = learned(data,ptr-0x8000000,level)
            roster.append([national[mon],level,item if flags&2 else 0,iv*31//255,*filter(bool,moves)])
            pos += 16 if flags&1 else 8
        items = struct.unpack_from("<4H",data,row+(10 if jp else 16))
        profile = [data[end-14 if jp else end-16],struct.unpack_from("<I",data,end-12)[0],
                   sum(m[3] for m in roster)//count,*filter(bool,items)]
        key = (code,data[188],tid)
        assert expected==roster,(key,expected,roster)
        assert profiles[tid]==[profile],(key,profiles[tid],profile)
        identity = (flags,data[row+3],254 if data[row+2]&128 else 0)
        assert identities[tid]==identity,(key,identities[tid],identity)
    return len(teams),sum(map(len,teams.values()))

def verify(path, addresses):
    with path.open("rb") as f:
        f.seek(172)
        code = f.read(4).decode("ascii", "replace")
    if code[:3] not in ("AXV", "AXP", "BPR", "BPG", "BPE"):
        return None
    data = path.read_bytes()
    jp = code.endswith("J")
    offset = 0 if code.startswith("AX") else 4 if code.startswith("BPE") else 2
    expected = addresses[offset + int(not jp)]
    # Thumb: ldr table, ldr ID address, ldrh ID, multiply by the
    # regional trainer stride (32/40), then load trainer class at +1.
    pattern = bytes.fromhex("0088400140184078" if jp else "018888004018c00080184078")
    def literal(pc):
        return struct.unpack_from("<I", data, ((pc + 4) & ~3) + data[pc]*4)[0]
    hits = []
    tables = set()
    for m in re.finditer(pattern, data):
        k = m.start()
        if k % 2 or k < 4 or data[k-1] != 0x48 or data[k-3] != (0x49 if jp else 0x4a):
            continue
        if 0x08000000 <= literal(k-4) < 0x08000000 + len(data):
            tables.add(literal(k-4)-0x8000000)
            hits.append(literal(k-2))
    assert len(hits) >= 2 and set(hits) == {expected}, (code, list(map(hex,hits)), hex(expected))
    assert len(tables)==1
    return code, data[188], *compare(data,code,tables.pop())

if __name__ == "__main__":
    source = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
    body = source.split("local function trainerParty()",1)[1].split("local id=",1)[0]
    addresses = [int(n,16) for n in re.findall(r"0x2[0-9a-f]{6}",body)]
    assert len(addresses) == 6
    files = [Path(s) for s in sys.argv[1:]] or Path("roms").rglob("*.gba")
    versions = {verify(path, addresses) for path in files} - {None}
    if not versions:
        raise SystemExit("No supported GBA ROMs found")
    print("GBA versions:",len(versions),"trainers:",sum(v[2] for v in versions),"members:",sum(v[3] for v in versions))
