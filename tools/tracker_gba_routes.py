"""Reconcile Ironmon GBA layouts with the packaged PF Gen 3 encounter tables."""
import ctypes
import gzip
import unicodedata
from pathlib import Path

# EncounterSlot::hSlot, in the bridge's terrain order.
METHODS = ['Walking','Surfing','Old Rod','Good Rod','Super Rod','RockSmash']
WATER = [60,30,5,4,1]
RATES = [[20,20,10,10,10,10,5,5,4,4,1,1], WATER, [70,30], [60,20,20], [40,40,15,4,1], WATER]

def norm(s):
    return ''.join(x for x in unicodedata.normalize('NFKD',s.lower()) if x.isalnum()).replace('pokemansion','pokemonmansion')

def aliases(v):
    # PF packs shared floors once. Keys are Ironmon layout IDs, values are
    # encounter table numbers, never indices in a filtered combo box.
    ids = {}

    def assign(first, *values):
        ids.update(enumerate(values, first))

    if v <= 2:
        emerald = v == 2
        assign(137 if emerald else 138, *([18]*3 + [40 if emerald else 21]*3))  # Mt. Pyre
        assign(148 if emerald else 149, *([62 if emerald else 32]*7))  # Seafloor
        if emerald:
            assign(157, 66)
            assign(238, 74, 73, 72, 20)
            assign(394, 98, 97)
            assign(336, *([99]*6))
            assign(379, 99, 99, 107, 107, 107)
            assign(388, 107)
            assign(400, 112, 112)
            assign(431, 123)
        else:
            assign(158, 35, 36, 36, 36, 36)
            assign(239, 89, 90, 91, 92)
        assign(164 if emerald else 165, *([82 if emerald else 44]*6))
        assign(167 if emerald else 168, 92 if emerald else 47)  # Shoal Cave ice room
        assign(189 if emerald else 190, 22 if emerald else 50)
        assign(288 if emerald else 289, 45 if emerald else 14)
    else:
        ids = {109:107, 219:107, 125:13, 127:13, 143:16, 144:16, 145:16,
               164:35, 165:35, 240:73, 241:74, 246:75, 248:77, 254:83, 257:86, 280:40}
        assign(282, 41, 42, 41, 44, 45, 46, 47, 48, 49)
        assign(293, 51, 52, 52, 54)
        assign(321, *([56]*10 + [66]*4))
        assign(335, 0, 1, 2, 3, 4)
        assign(362, 5, 6)
    return ids

def reconcile(code, data):
    v=['AXV','AXP','BPE','BPR','BPG'].index(code)
    f=['rs','rs','e','frlg','frlg'][v]
    names={}
    for lang in ('en','zh'):
        for line in Path(f'assets/gen3/{f}_{lang}.txt').read_text(encoding='utf-8-sig').splitlines():
            if ',' in line:
                index,name=line.split(',',1)
                names.setdefault(norm(name),set()).add(int(index))
    dll=ctypes.CDLL(str(Path('dist/pilot_pf3.dll').resolve()))
    tables={}
    for i,method in enumerate(METHODS):
        slots=(ctypes.c_uint*7168)()
        count=dll.areaList(v,i,0,slots,512)
        assert 0<=count<=512
        for j in range(count):
            area=slots[14*j]
            pool={}
            for x,rate in zip(slots[14*j+1:14*j+14],RATES[i]):
                dex,lo,hi=x&65535,x>>16&255,x>>24
                assert 1<=dex<=386 and 1<=lo<=hi<=100,(code,area,method,dex,lo,hi)
                low,high,total=pool.get(dex,(lo,hi,0))
                pool[dex]=min(low,lo),max(high,hi),total+rate
            tables[area,method]=pool
    ids=aliases(v)
    output=[]
    seen=set()
    for line in data.splitlines():
        r=line.split('\t')
        if r[0]=='R':
            layout=int(r[1])
            choices=names.get(norm(r[2]),set())|names.get(norm(r[3]),set())
            area=ids.get(layout,next(iter(choices)) if len(choices)==1 else None)
        if r[0]!='W' or r[2] not in METHODS:
            output.append(line)
            continue
        # Final legendary rooms have no corresponding regular PF encounter table.
        if (v<2 and layout==163) or (v==2 and layout==162):
            output.append(line)
            continue
        method=r[2]
        if (layout,method) in seen:
            continue
        seen.add((layout,method))
        pool=tables[area,method]
        for dex,(lo,hi,rate) in pool.items():
            output.append(f'W\t{layout}\t{method}\t{dex}\t{lo}\t{hi}\t{rate}\t{area}')
        if v<3 and layout==35 and method.endswith(' Rod'):
            output.append(f'W\t35\t{method}\t349\t20\t25\t0.0\t{area}')
    return '\n'.join(output)

if __name__=='__main__':
    for code in ('AXV','AXP','BPE','BPR','BPG'):
        path=Path(f'assets/ironmon/routes{code}.gz')
        data=reconcile(code,gzip.decompress(path.read_bytes()).decode())
        assert reconcile(code,data)==data
        path.write_bytes(gzip.compress(data.encode(),mtime=0))
        print(code,len(data.splitlines()))
