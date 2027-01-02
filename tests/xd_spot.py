"""Check both XD RNG streams against the native generator, including batch boundaries."""
import ctypes as c
from pathlib import Path

dll = c.CDLL(str(Path("build/Nds/pilot_pf3.dll").resolve()))
areas = (c.c_uint * 512)()
assert dll.areaList(6, 0, 0, areas, 32) == 3
out = (c.c_uint * 1000000)()
trainer = 0xF744F688
def stream(seed, length):
    values = [seed]
    for _ in range(length):
        values.append((values[-1] * 214013 + 2531011) & 0xffffffff)
    return values

food = stream(0xAC71BF3F, 1000005)
enc = stream(0x0F148F32, 120)
def expected(species, first, count, width, shiny):
    for i in range(first, first + count):
        a,b,r,h,l = [x >> 16 for x in food[i+1:i+6]]
        if a%3 or b%100<10:
            continue
        slot = int(r%100>50) + int(r%100>85)
        xor = h ^ l ^ 63112 ^ 63300
        kind = 2 if not xor else int(xor<8)
        if shiny and not kind:
            continue
        for j in range(7, 7+width):
            lo,hi = enc[j+4]>>16,enc[j+5]>>16
            iv = (lo&32767) | ((hi>>5&1023)<<15) | ((hi&31)<<25)
            yield (i,h<<16|l,species[slot],enc[j],iv,j,kind)

def generate(area, first, count, width, shiny):
    q = (c.c_uint * 45)(6,2,0,area,food[0],0,0,trainer,0,0,shiny)
    q[20:26] = [31]*6
    q[40],q[41],q[44] = 7,width,enc[0]
    batch = 100000//width
    for pos in range(0,count,batch):
        q[5],q[6] = first+pos,min(count-pos,batch)
        n = dll.encounters(q,45,out,100000)
        assert 0 <= n <= 100000
        for k in range(0,n*10,10):
            yield tuple(out[k+i] for i in (0,1,2,4,5,6,8))

for area,species in enumerate(((27,207,328),(187,231,283),(41,304,194))):
    assert areas[14*area+1:14*area+4] == list(species)
    for args in ((39,1051,100,0),(0,1000000,1,3)):
        rows = list(generate(area,*args))
        assert rows == list(expected(species,*args))
        assert {row[2] for row in rows} == set(species)
        print(area,args,len(rows))
