"""Check the Forecast routine and the active3 bridge without running a game."""
from pathlib import Path
import struct
import sys

from lupa.lua54 import LuaRuntime


source = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
check = LuaRuntime().execute("""
return function(id,rev,base,sky)
 local pilotDir,mem="",{[0x080000ac]=string.unpack("<I4",id),[0x080000bc]=rev}
 local function peek(_,a)return assert(mem[a])end
 local emu={read32=peek,read8=peek}
""" + source[:source.index("-- Real96 PokeLua roamer")] +
    source[source.index("local mons=rs and"):source.index("local turns=rs and")] +
    source[source.index("local function battleTypes("):source.index("local function rivalName(")] + r"""
 assert(mons==base and sky==mons+((rs or frlg) and 0x338 or 0x348))
 for pos,slot in ipairs{0,6,1,7} do
  local p=base+88*(pos-1)
  mem[p+0x48],mem[p+0x50]=42,0
  for _,sample in ipairs{{10,9,59,59},{11,10,59,59},{15,14,59,59},{0,0,59,59},
                         {16,15,77,76},{11,10,13,13}} do
   mem[p+0x20],mem[p+0x21],mem[p+0x22]=sample[3],sample[1],sample[1]
   local t=sample[2]
   assert(battleTypes(p,slot)=="active3 "..slot.." 42 "..t.." "..t.." 0 "..sample[4].."\n")
  end
 end
 return true
end
""")


def literal(data, pc):
    addr = ((pc + 4) & ~3) + data[pc] * 4
    return struct.unpack_from("<I", data, addr)[0]


def verify(path):
    with path.open("rb") as rom:
        rom.seek(172)
        code = rom.read(4).decode("ascii", "replace")
        if code[:3] not in ("AXV", "AXP", "BPE", "BPR", "BPG"):
            return None
        rom.seek(0)
        data = rom.read()
    # Thumb: index gBattleMons by 88, require Castform, Forecast and nonzero HP.
    entry = bytes.fromhex("70b581b00006060e0025194958207043441821881748814244d1201c203000783b283fd1208d00283cd0")
    assert data.count(entry) == 1, code
    pc = data.index(entry)
    assert literal(data, pc+20) == 385
    assert data[pc+44:pc+52] == bytes.fromhex("132000210d220023")  # Cloud Nine
    assert data[pc+64:pc+72] == bytes.fromhex("132000214d220023")  # Air Lock
    assert data[pc+102:pc+108] == bytes.fromhex("15700d700120")  # restore normal
    # Check the weather mask, both type stores and form-change result.
    for i, (mask, kind) in enumerate(((96, 10), (7, 11), (128, 15))):
        p = pc+216+i*44
        assert data[p:p+6] == bytes([mask, 32, 8, 64, 0, 40])
        assert data[p+34:p+42] == bytes([kind, 32, 16, 112, 8, 112, 2+i, 37])
    assert check(code, data[188], literal(data, pc+10), literal(data, pc+168))
    return code, data[188]


if __name__ == "__main__":
    files = [Path(s) for s in sys.argv[1:]] or Path("roms").rglob("*.gba")
    versions = [v for path in files if (v := verify(path))]
    if not versions:
        raise SystemExit("No supported GBA ROMs found")
    print("Forecast and active3:", len(versions), "ROMs,", len(set(versions)), "code/revision pairs OK")
