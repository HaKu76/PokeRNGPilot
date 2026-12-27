"""Read-only check of GBA tracker output against local battery saves (lupa.lua54)."""
from pathlib import Path
import re
import struct
import sys

from lupa.lua54 import LuaRuntime


# PKHeX SaveBlock3Large/Small: records, wallet, security key, flags, first badge.
LAYOUTS = {
    "RS": (0x1540, 0x490, None, 0x1220, 0x807),
    "E": (0x159C, 0x490, 0xAC, 0x1270, 0x867),
    "FRLG": (0x1200, 0x290, 0xF20, 0xEE0, 0x820),
}
GAMES = {"ruby": "RS", "sapphire": "RS", "emerald": "E",
         "firered": "FRLG", "leafgreen": "FRLG"}
COMMON = (0, 5, 7, 8, 9, 11, 12, 15, 16, 19, 27, 38)


def blocks(slot):
    if len(slot) != 0xE000:
        return
    sectors = {}
    versions = set()
    for start in range(0, 0xE000, 0x1000):
        index, check, signature, version = struct.unpack_from("<HHII", slot, start + 0xFF4)
        if signature != 0x08012025 or index >= 14 or index in sectors:
            return
        value = sum(struct.unpack_from("<992I", slot, start)) & 0xFFFFFFFF
        if (value + (value >> 16)) & 0xFFFF != check:
            return
        sectors[index] = slot[start:start + 0xF80]
        versions.add(version)
    if len(versions) == 1:
        return sectors[0], b"".join(sectors[i] for i in range(1, 5))


def check_rejections(slot):
    # Only mutate in-memory copies of the first known-good slot.
    for offset in (0, 0xFF6, 0xFF8, 0xFFC):
        damaged = bytearray(slot)
        damaged[offset] ^= 1
        if blocks(damaged) is not None:
            raise AssertionError(f"Accepted damaged sector at {offset:x}")
    if blocks(slot[:0x1000] + slot[:-0x1000]) is not None or blocks(slot[:-1]) is not None:
        raise AssertionError("Accepted duplicate or truncated sectors")


def expected(small, large, layout):
    offset, wallet, key, flags, badge = LAYOUTS[layout]
    mask = struct.unpack_from("<I", small, key)[0] if key else 0
    stats = [v ^ mask for v in struct.unpack_from("<50I" if layout == "RS" else "<52I", large, offset)]
    money = struct.unpack_from("<I", large, wallet)[0] ^ mask
    hours, minutes, seconds = struct.unpack_from("<HBB", small, 14)
    badges = sum((large[flags + i//8] >> (i % 8)) & 1 for i in range(badge, badge + 8))
    seen, caught = [(int.from_bytes(small[i:i+49], "little") & ((1 << 386)-1)).bit_count()
                    for i in (0x5C, 0x28)]
    return {"trainer3": [hours*3600 + minutes*60 + seconds, money, badges, seen, caught, stats[15]+stats[16]],
            "counts3": stats, "stats": [stats[i] for i in COMMON]}


def reader():
    source = Path("scripts/emerald_native.lua").read_text(encoding="utf-8")
    body = source[source.index("local counters="):source.index("local function daycare3")]
    badges = next(line.strip() for line in source.splitlines() if line.strip().startswith("badges=frlg "))
    return LuaRuntime().execute("""
        return function(rs,frlg,fetch)
          local save,sb=0x02010000,0x02001000
          local block2=rs and sb or 0x03000010
          local function read(addr)
            if addr==0x03000010 then return sb end
            return fetch(addr,4)
          end
          local emu={read8=function(_,addr)return fetch(addr,1) end,
                     read16=function(_,addr)return fetch(addr,2) end}
          local badges
    """ + body + "\n" + badges + "\nreturn gameStats(save,badges) end")


def verify(run, layout, small, large):
    def fetch(addr, size):
        data, pos = (large, addr-0x02010000) if addr >= 0x02010000 else (small, addr-0x02001000)
        if pos < 0 or pos+size > len(data):
            raise AssertionError("Read outside reconstructed save blocks")
        return int.from_bytes(data[pos:pos+size], "little")

    lines, fishing, smash = run(layout == "RS", layout == "FRLG", fetch)
    actual = {}
    for line in lines.splitlines():
        tag, *fields = line.split()
        if tag in actual:
            raise AssertionError(f"Duplicate {tag}")
        actual[tag] = list(map(int, fields))
    reference = expected(small, large, layout)
    if actual != reference or (fishing, smash) != (reference["counts3"][12], reference["counts3"][19]):
        raise AssertionError(f"{layout}: inconsistent gameStats output")
    return sum(map(len, reference.values()))


if __name__ == "__main__":
    root = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("dist")
    run = reader()
    total = fields = 0
    for path in sorted((root/"saves"/"GBA").glob("*.sav")):
        name = re.sub("[^a-z]", "", path.stem.lower())
        games = [g for g in GAMES if g in name]
        if len(games) != 1 or path.stat().st_size not in (131072, 131088):
            continue
        data = path.read_bytes()
        for start in (0, 0xE000):
            sample = blocks(data[start:start+0xE000])
            if sample:
                if not total:
                    check_rejections(data[start:start+0xE000])
                fields += verify(run, GAMES[games[0]], *sample)
                total += 1
                print(games[0], start//0xE000, "OK")
    if not total:
        raise SystemExit("No supported GBA samples")
    print("Valid slots:", total, "Compared fields:", fields)
