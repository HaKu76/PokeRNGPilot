"""Compare GBA pickup Delay inference with the PF generator (requires lupa)."""
import ctypes as c
from pathlib import Path
from lupa.lua54 import LuaRuntime

source = Path('scripts/emerald_native.lua').read_text(encoding='utf8')
def fragment(start, end):
    i = source.index(start)
    return source[i:source.index(end, i)]

lua = LuaRuntime()
lua.compile(source)
measure = lua.execute(
    fragment('local function distance(', 'local initial=') +
    fragment('local function nextSeed(', '\n') + '\n' +
    fragment('local function pickupDelay(', 'local function retryPickup(') +
    """return function(game,held,input,last,a,b,pid,iv)
        rs,frlg,goalPid,press=game<2,game>2,held,input
        seed=function() return last end
        return pickupDelay({parents={a,b}},pid,iv)
    end""")
api = c.CDLL(str(Path('build/Nds/pilot_pf3.dll').resolve())).encounters
def pack(values):
    return sum(values[k] << (5*i) for i,k in enumerate((0,1,2,5,3,4)))

seeds = [0]
for _ in range(4350):
    seeds.append((seeds[-1]*0x41c64e6d+0x6073) & 0xffffffff)
checks = 0
for game in range(5):
    for method in (range(3) if game == 2 else range(3,7)):
        q = [0]*47
        q[:4] = game,1,2,0xdeafc227 if game==2 else 0xc227
        q[6],q[11],q[12] = 1,method,255
        q[20:26] = [31]*6
        q[26:38] = [23,9,3,6,27,16,18,5,1,26,25,17]
        q[38:42] = 20,0,4260,32
        rows = (c.c_uint32*320)()
        assert api((c.c_uint32*47)(*q),47,rows,32)==32
        for i in range(0,320,10):
            frame,pid,iv = rows[i+6],rows[i+1],rows[i+5]
            packed = pack([(iv>>(5*j))&31 for j in range(6)])
            result = measure(game,q[3],seeds[frame-3],seeds[frame+12],
                             pack(q[26:32]),pack(q[32:38]),pid,packed)
            if result is None:
                continue  # Multiple possible rolls cannot establish Delay.
            delay,actual = result
            assert delay==3 and actual in (-1,method if game==2 else method-3),(game,method,frame,result)
            checks+=1
assert checks>=590, checks
print(checks,'PF pickup rolls matched')
