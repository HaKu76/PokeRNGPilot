"""Cross-check native tracker battle positions against each local GBA ROM."""
from pathlib import Path
import re
import struct
import sys

from lupa.lua54 import LuaRuntime


source = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
slots = Path("tests/gba_tracker_slots.lua").read_text(encoding="utf8")
lua = LuaRuntime()
# Reuse the isolated frame callback, party builder and sparse memory in the
# slot regression. The ROM header selects the real native address layout.
probe = lua.execute(slots[:slots.index("local function first(ram,party)")] + """
return function(id,rev)
 local pilotDir=""
 local emu={
  read32=function(_,a)assert(a==0x080000ac)return string.unpack("<I4",id)end,
  read8=function(_,a)assert(a==0x080000bc)return rev end
 }
""" + source[:source.index("-- Real96 PokeLua roamer")] +
    source[source.index("local mons=rs and"):source.index("local turns=rs and")] +
    source[source.index(" local address=rs and",source.index("local function trainerParty()")):
           source.index(" local id=emu:read16(address)",source.index("local function trainerParty()"))] + """
 layouts[id]={party,countAddress,enemy,mons,frlg and block2 or nil}
 local function battle(count,left,second,right)
  local report,rows=snapshot(id,6,function(ram)
   ram[0x080000bc]=rev
   ram[flagsAddr],ram[address]=count==4 and 9 or 8,37
   ram[mons-24]=count
   for i=0,5 do
    fill(ram,party+i*100,i,2,false,25+i)
    fill(ram,enemy+i*100,6+i,2,false,104+i)
   end
   for i,slot in ipairs{2,left,second,right} do
    local base=mons+88*(i-1)
    local target=i%2==0
    ram[mons-22+2*(i-1)]=slot
    ram[base]=(target and 104 or 25)+slot
    ram[base+0x48]=2400+(target and 6 or 0)+slot
    ram[base+0x28]=i
   end
  end)
  assert(report:find("\\nencounter3 T\\n",1,true),id)
  assert(report:find("\\ntrainer-party 37 0 104 5 105 5 106 5 107 5 108 5 109 5\\n",1,true),id)
  assert(rows[10]:match("^2 "),id)
  assert(rows[5]:match("^27 2402 5 19088743 20 0 0 0 0 0 1 "),id)
  assert(rows[9]:match("^"..(104+left).." "..(2406+left).." 5 19088743 20 0 0 0 0 0 2 "),id)
  return report,rows
 end
 local single=battle(2,4,0,5)
 assert(single:find("\\nfoe-slots 4 -1\\n",1,true) and not single:find("\\ndouble ",1,true),id)
 local pair,rows=battle(4,4,0,5)
 assert(pair:find("\\nfoe-slots 4 5\\ndouble 0 109 2411 5 19088743 20 0 0 0 0 0 4 ",1,true),id)
 assert(rows[3]:match("^25 2400 5 19088743 20 0 0 0 0 0 3 "),id)
 local swapped=battle(4,5,0,4)
 assert(swapped:find("\\nfoe-slots 5 4\\ndouble 0 108 2410 ",1,true),id)
 for _,invalid in ipairs{{2,4},{6,6}} do
  local vacant=battle(4,4,invalid[1],invalid[2])
  assert(vacant:find("\\nfoe-slots 4 -1\\ndouble -1 -\\n",1,true),id)
 end
 return party,enemy,mons
end
""")


def literal(data, pc):
    # Thumb LDR r0,[pc,#imm*4] uses the aligned PC four bytes ahead.
    assert data[pc+1] == 0x48
    return struct.unpack_from("<I", data, ((pc+4) & ~3) + data[pc]*4)[0]


def readers(data, pattern):
    # Ignore the literal's regional displacement byte, then require alignment.
    for match in re.finditer(re.escape(bytes.fromhex(pattern)), data):
        pc = match.start()-1
        if pc >= 0 and pc % 2 == 0:
            yield pc


def verify(path):
    with path.open("rb") as rom:
        rom.seek(172)
        code = rom.read(4).decode("ascii", "replace")
        if code[:3] not in ("AXV","AXP","BPE","BPR","BPG"):
            return None
        rom.seek(0)
        data = rom.read()
    rev = data[188]
    party,enemy,mons = probe(code,rev)
    # The count loop and the battler array lookup (88 bytes per entry)
    # independently anchor the two sides of the party-index array.
    counts = [literal(data,p) for p in readers(data,"480078804500da77e7")]
    arrays = [literal(data,p) for p in readers(data,"482a78582151430b18")]
    assert counts == [mons-24] and arrays == [mons], (code,rev,counts,arrays)
    # The game reads a halfword slot, multiplies by the 100-byte party
    # stride, and loads either the player's or the trainer's party base.
    lookups = list(readers(data,"481818018864204143"))
    expected = 12 if code.startswith("AX") else 16 if code.startswith("BPE") else 13
    assert len(lookups) == expected, (code,rev,len(lookups))
    assert {literal(data,p) for p in lookups} == {mons-22}, (code,rev)
    assert {literal(data,p+10) for p in lookups} == {party,enemy}, (code,rev)
    return code,rev,len(lookups)


if __name__ == "__main__":
    paths = [Path(s) for s in sys.argv[1:]] or Path("roms").rglob("*.gba")
    versions = {verify(path) for path in paths} - {None}
    if not versions:
        raise SystemExit("No supported GBA ROMs found")
    print("GBA code/revision pairs:",len(versions),"party-index readers:",sum(v[2] for v in versions),"OK")
