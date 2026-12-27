"""Offline checks for the GBA field snapshot, weather timer and Air Lock."""
from pathlib import Path
import re
import struct
import sys

from lupa.lua54 import LuaRuntime


source = Path("scripts/emerald_native.lua").read_text(encoding="utf8")


def section(start, end):
    pos = source.index(start)
    return source[pos:source.index(end, pos)]


lua = LuaRuntime()
lua.compile(source)
check_snapshot = lua.execute("""
return function(id, rev, weather, terrain)
 local pilotDir,ram = "",{[0x080000ac]=string.unpack("<I4",id),[0x080000bc]=rev}
 local function peek(_,a) return assert(ram[a], "unexpected read at "..a) end
 local emu = {read8=peek,read32=peek}
""" + section("-- Loaded in the native", "-- Real96 PokeLua roamer") +
    section("local mons=rs and", "local turns=rs and") +
    section("local function battleTypes(", "local function rivalName(") +
    section("local function fieldSummary(", "local attack={") +
    section("local rockResult,terrainAddr", "function fishing:area(") + r"""
 assert(terrainAddr==terrain)
 for i=0,3 do ram[mons+i*88+0x50]=0 end
 for _,n in ipairs{2,4} do
  -- Permanent weather may retain the previous temporary weather's counter.
  for _,sample in ipairs{{1,5,5},{1,1,1},{5,4,0},{2,4,0},{4,4,0},{8,3,3},
    {16,3,0},{24,3,0},{32,2,2},{64,2,0},{96,2,0},{128,1,1},{0,5,0},
    {8,255,0},{9,2,0,0},{255,4,0,0}} do
   ram[weather],ram[weather+0x2c]=sample[1],sample[2]
   for _,area in ipairs{0,1,2,3,4,5,6,7,8,19,20,255} do
    ram[terrain]=area
    local expected="field-status "..(sample[4] or sample[1]).." "..sample[3]..(" 0"):rep(n)
    if area<=19 then expected=expected.."\nbattle-terrain "..area end
    assert(fieldSummary(n,terrainAddr)==expected,id.." weather "..sample[1])
   end
  end
 end
 -- Suppression never removes the field weather. Active abilities use the
 -- same IDs as the shared tracker list, including after a mid-battle change.
 ram[weather],ram[weather+0x2c],ram[terrain]=1,4,3
 for i,slot in ipairs{0,6,1,7} do
  local b=mons+(i-1)*88
  ram[b+0x48],ram[b+0x21],ram[b+0x22]=42,16,2
  for _,pair in ipairs{{13,13},{77,76},{76,0},{255,0},{26,26}} do
   ram[b+0x20]=pair[1]
   assert(battleTypes(b,slot)=="active3 "..slot.." 42 15 2 0 "..pair[2].."\n")
   assert(fieldSummary(4,terrainAddr)=="field-status 1 4 0 0 0 0\nbattle-terrain 3")
  end
 end
 return true
end
""")


def readers(data, pattern):
    for match in re.finditer(re.escape(bytes.fromhex(pattern)), data):
        pc = match.start() - 1
        if pc % 2 == 0:
            yield pc


def literal(data, pc):
    offset = ((pc + 4) & ~3) + data[pc] * 4
    return struct.unpack_from("<I", data, offset)[0]


def verify(path):
    with path.open("rb") as rom:
        rom.seek(172)
        code = rom.read(4).decode("ascii", "replace")
        if code[:3] not in ("AXV", "AXP", "BPE", "BPR", "BPG"):
            return None
        rom.seek(0)
        data = rom.read()
    # Each weather handler reads gBattleWeather, tests its own mask, then
    # decrements gWishFutureKnock.weatherDuration at offset 0x28.
    addresses = set()
    for mask, delta in ((7, 22), (24, 22), (96, 20), (128, 12)):
        pc, = readers(data, f"4b1a88{mask:02x}2010400028")
        weather = literal(data, pc)
        timer = pc + delta
        assert data[timer+1:timer+10] == bytes.fromhex("492831087801380870")
        assert literal(data, timer) == weather + 4
        addresses.add(weather)
    weather, = addresses
    starts = [literal(data, pc) for pc in readers(data, "48283005210170")]
    assert starts == [weather + 4] * 3  # movs r1,#5 before the timer store
    terrain_pc, = readers(data, "480078072848d880000249401800688746")

    # Two ability checks before testing rain: Cloud Nine=13, Air Lock=77.
    check, = (pc for pc in readers(data, "480188072008400028")
              if data[pc-42:pc-34] == bytes.fromhex("132000210d220023")
              and data[pc-18:pc-10] == bytes.fromhex("132000214d220023"))
    assert literal(data, check) == weather
    rayquaza = bytes.fromhex("69965a5f965a100203")
    assert data.count(rayquaza) == 1 and data[data.index(rayquaza)+22] == 77
    assert check_snapshot(code, data[188], weather, literal(data, terrain_pc))
    return code, data[188]


if __name__ == "__main__":
    names = Path("assets/gen3/abilities_en.txt").read_text(encoding="utf-8-sig").splitlines()
    assert names[12] == "Cloud Nine" and names[75] == "Air Lock"
    entry = Path("assets/ironmon/species.txt").read_text(encoding="utf8").splitlines()[405]
    assert entry.split()[4:6] == ["76", "76"]
    files = [Path(s) for s in sys.argv[1:]] or Path("roms").rglob("*.gba")
    versions = [version for path in files if (version := verify(path))]
    if not versions:
        raise SystemExit("No supported GBA ROMs found")
    print("GBA field, weather and active abilities:", len(versions), "ROMs,",
          len(set(versions)), "code/revision pairs OK")
