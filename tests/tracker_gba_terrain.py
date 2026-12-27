"""Check GBA terrain and Rock Smash against synthetic inputs and local ROMs."""
from pathlib import Path
import re
import struct
import sys

from lupa.lua54 import LuaRuntime


source = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
lua = LuaRuntime()
lua.compile(source)
probe = lua.execute("""
return function(id, rev)
 local pilotDir,ram = "",{}
 local emu = {
  read32=function(_,a)
   if a==0x080000ac then return string.unpack("<I4",id) end
   return assert(ram[a], "unexpected flag read")
  end,
  read8=function(_,a)
   if a==0x080000bc then return rev end
   return assert(ram[a], "unexpected terrain read")
  end,
  read16=function(_,a) return assert(ram[a], "unexpected result read") end
 }
""" + source[:source.index("-- Real96 PokeLua roamer")] +
    source[source.index("local mons=rs and"):source.index("local turns=rs and")] +
    source[source.index("local fishing={}"):source.index("local inputLog=")] + """
 if not terrainAddr or not rockResult then
  assert(not terrainAddr and not rockResult)
  assert(not fishing:area(1,1,0,1,0,nil))
  assert(not fishing:area(2,1,0,2,0,11))
  return
 end
 ram[flagsAddr],ram[rockResult] = 0,1
 local function area(frame,rocks,pid)
  return fishing:area(frame,1,0,rocks,0,pid)
 end
 for i,terrain in ipairs{0,3,4,5,19,20,255} do
  ram[terrainAddr]=terrain
  local expected=({"Walking","Underwater","Surfing","Surfing","Walking"})[i]
  assert(area(i,0,i)==(expected and "wild-area "..expected))
 end
 ram[terrainAddr]=4
 assert(not area(8,1,nil))
 assert(area(9,1,11)=="wild-area RockSmash")
 ram[rockResult]=0
 assert(area(10,1,11)=="wild-area RockSmash")
 assert(area(11,1,12)=="wild-area Surfing")
 assert(area(12,2,13)=="wild-area Surfing")
 ram[rockResult]=1
 assert(area(13,2,14)=="wild-area Surfing")
 assert(area(14,4,15)=="wild-area Surfing")
 assert(area(80,5,16)=="wild-area Surfing")
 assert(area(1,6,17)=="wild-area Surfing")
 assert(fishing:area(2,2,0,7,0,18)=="wild-area Surfing")
 assert(fishing:area(3,2,1,8,264,19)=="fishing-rod 264")
 return terrainAddr,rockResult,selection
end
""")


def terrain_readers(data):
    # Thumb literal load, byte read, range check and terrain jump table.
    for pattern in ("480078072848d880000249401800688746", "48007809285dd880000349401800688746"):
        signature = bytes.fromhex(pattern)
        pc = data.find(signature) - 1
        assert pc >= 0 and pc % 2 == 0 and data.count(signature) == 1
        yield struct.unpack_from("<I", data, ((pc + 4) & ~3) + data[pc] * 4)[0]


def special_results(data, selection):
    # Locate the 16 script variables via the independent item selection pointer
    # at 0x800E. Check the layout of the twelve leading variables and tail.
    for match in re.finditer(re.escape(struct.pack("<I", selection)), data):
        pos = match.start() - 14 * 4
        if pos < 0 or pos % 4 or pos + 64 > len(data):
            continue
        table = struct.unpack_from("<16I", data, pos)
        result = table[13]
        if (table[:12] == tuple(range(result - 24, result, 2)) and
                table[12] == result + 4 and table[15] == result + 2):
            yield result


def verify(path):
    with path.open("rb") as rom:
        rom.seek(172)
        code = rom.read(4).decode("ascii", "replace")
        if code[:3] not in games:
            return None
        rom.seek(0)
        data = rom.read()
    revision = data[188]
    terrain, result, selection = probe(code, revision)
    assert set(terrain_readers(data)) == {terrain}, (code, revision, hex(terrain))
    assert set(special_results(data, selection)) == {result}, (code, revision, hex(result))
    return code, revision


if __name__ == "__main__":
    games = {"AXV": 2, "AXP": 2, "BPE": 0, "BPR": 1, "BPG": 1}
    supported = set()
    for game, max_en in games.items():
        for language in "JEDFSI":
            code = game + language
            last = max_en if language == "E" else 0
            for revision in range(last + 1):
                assert probe(code, revision)
                supported.add((code, revision))
            assert probe(code, last + 1) is None
        assert probe(game + "X", 0) is None
    print("Synthetic terrain and Rock Smash:", len(supported), "supported, 35 unsupported OK")
    files = [Path(arg) for arg in sys.argv[1:]] or Path("roms").rglob("*.gba")
    versions = [version for path in files if (version := verify(path))]
    if not versions:
        raise SystemExit("No supported GBA ROMs found")
    print("ROMs:", len(versions), "code/revision pairs:", len(set(versions)), "OK")
