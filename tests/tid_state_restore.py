"""Read-only Emerald naming state regression. Optional argument: BPEJ rev 0 .ss1."""
from pathlib import Path
import sys
import zlib
from lupa.lua54 import LuaRuntime

script = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
def part(a,b):
    i = script.index(a)
    return script[i:script.index(b,i)]

mem = bytearray(0x61000)
if len(sys.argv)>1:
    png = Path(sys.argv[1]).read_bytes()
    mem[:] = zlib.decompress(png[png.index(b"gbAs")+4:])
    assert len(mem)==0x61000
else:
    for i,v in [(0x41000,59476),(0x1eae0,59476),(0x1eaf0,0x02024768),
                (0x45772,7307<<16),(0x1b364,0x080313b9)]:
        mem[i:i+4]=v.to_bytes(4,"little")

def load(addr,size):
    if addr==0x080000bc:
        return 0
    i={2:0x21000,3:0x19000,4:0x400}[addr>>24]+(addr&0xffffff)
    return int.from_bytes(mem[i:i+size],"little")

lua=LuaRuntime()
lua.globals().loadmem=load
lua.compile(script)
lua.execute("""
jp=true
rngAddress=0x03005ae0
block2=rngAddress+16
frame=40519
emu={read8=function(_,a) return loadmem(a,1) end,
     read16=function(_,a) return loadmem(a,2) end,
     read32=function(_,a) return loadmem(a,4) end,
     currentFrame=function() return frame end}
""" + part("local function read(a)", "-- Address sets") +
part("local function seed()", "-- RS initializes") +
part("local function distance(", "local function advances()") + """
local function check(expected)
 trackSeed()
 watchNaming(false)
 restoreNaming(false)
""" + part("   local pair=ids()\n   if namedTid","   if stage==23") + """
 assert(pair==0 and namedTid==59476 and namedPair==7307*65536)
 assert(distance(initial,seed())==expected)
end
assert(seed()==59476)
check(0)
namedTid,namedPair,initial=nil,nil,0
lastNamingFrame=80000
frame=40520
function emu:read32(a)
 if a==rngAddress then return (59476*0x41c64e6d+0x6073)&0xffffffff end
 return loadmem(a,4)
end
check(1)
function emu:read32(a)
 if a==rngAddress then return 0x757ae596 end
 return loadmem(a,4)
end
frame=42177
check(1658)
namedTid,namedPair,initial=nil,nil,0
frlg=true
lastNamingFrame=nil
restoreNaming(false)
assert(namedTid==nil)
""")
print("BPEJ restore OK: TID 59476, advances 0 / 1 / 1658")
