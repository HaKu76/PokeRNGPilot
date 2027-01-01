"""Prepare Route 4 battery copies. No emulator launches or file writes.

gate(code, raw) prepares the north exit of gate 51. Walk north on Thursday
(Black 2) or Monday (White 2), save in-game on Route 4, then use
positioned(code, raw) on the new battery. The game must create the bird.
"""
import binascii
import hashlib
import struct
from datetime import date

from nds_bw2_route import CODES, rom_for, require


# SHA-256 of the input copies and trainer IDs, including both save slots.
SOURCES = {
    "IRE": ("6a61b91267eaa26048562c7e37e1d077bdb6e5256c7d38b11f85c3e6b5d4b16c", 0x3f71efaf),
    "IRD": ("27ec06d774ef86abb95c52c648f73f07d80749943550461b3477f53d85cfab87", 0xae08ce19),
}
# Map, actor, local script, tile x/y, elevation, species, PF template, DS weekday.
BIRDS = {
    "IRE": (326, 25, 8, 414, 569, 0, 630, 13, 4),
    "IRD": (551, 12, 10, 431, 545, 0xfffd, 628, 12, 1),
}
BLOCKS = {25: (0x18400, 0x9ec), 26: (0x18e00, 0x534), 27: (0x19400, 0xb0), 28: (0x19500, 0xa8),
          41: (0x1e200, 0x1400), 45: (0x1ff00, 0x4e0), 66: (0x23b00, 0xfc),
          69: (0x25800, 0x60)}
TABLE = 0x25f00
FLAGS = 0x1ff00 + 0x1af * 2
HAKU = "ＨＡＫＵ".encode("utf-16-le") + b"\xff\xff"


def shiny_charm(code):
    require(code in CODES, "Expected a B2/W2 cartridge")
    return int(code.startswith("IRD"))


def boot_date(code):
    require(code in CODES, "Expected a B2/W2 cartridge")
    return date(2026, 1, 5 if code.startswith("IRD") else 1)


def crc(data, pos, size):
    return binascii.crc_hqx(data[pos:pos+size], 0xffff).to_bytes(2, "little")


def validate(data, code):
    require(len(data) == 0x80000 and code in CODES, "Expected B2/W2 battery copy")
    for base in (0, 0x26000):
        table = base + TABLE
        require(crc(data, table, 0x94) == data[table+0xa2:table+0xa4], "Bad checksum table")
        for idx, (start, size) in BLOCKS.items():
            end, tag = base + start + size, table + 2 * idx
            require(crc(data, base+start, size) == data[end+2:end+4] == data[tag:tag+2],
                    f"Bad B2/W2 block {idx}")
        require(struct.unpack_from("<I", data, base+0x19414)[0] == SOURCES[code[:3]][1]
                and data[base+0x21104] == 0xff, "Unexpected trainer or story progress")
        items = struct.iter_unpack("<HH", data[base+0x18400:base+0x18dec])
        require(sum(qty for item, qty in items if item == 632) == shiny_charm(code),
                "Unexpected Shiny Charm")


def refresh(data, base, changed):
    table = base + TABLE
    for idx in changed:
        start, size = BLOCKS[idx]
        end, tag = base + start + size, table + 2 * idx
        data[end+2:end+4] = data[tag:tag+2] = crc(data, base+start, size)
    data[table+0xa2:table+0xa4] = crc(data, table, 0x94)


def gate(code, raw):
    data = bytearray(raw)
    validate(data, code)
    require(hashlib.sha256(data).hexdigest() == SOURCES[code[:3]][0], "Wrong B2/W2 input")
    for base in (0, 0x26000):
        data[base+0x19404:base+0x19414] = HAKU.ljust(16, b"\0")
        data[base+0x23ba4:base+0x23bb2] = HAKU.ljust(14, b"\0")
        # The entry script checks the weekday and flag 2774 before clearing
        # hide flag 902. Keep 902 set so a wrong day cannot fake a spawn.
        require(data[base+FLAGS+902//8] & 1 << (902%8), "Expected hidden bird before entry")
        data[base+FLAGS+2774//8] &= ~(1 << (2774%8))
        # Leave the original rail position. Both spawn and current position
        # must use field coordinates when entering the gate.
        struct.pack_into("<4I", data, base+0x19580, 51, 0x58000, 0, 0x28000)
        data[base+0x1959a] = 0
        struct.pack_into("<H",data,base+0x19504,51)
        struct.pack_into("<4I",data,base+0x1950c,0,0x58000,0,0x28000)
        # Map 28 also persists a rail actor cache, independent of PlayerSaveData.
        # Drop the old map's NPCs. Keep the protagonist's model and facing.
        if code.startswith("IRE"):
            cache = base + 0x1e200
            players = [p for p in range(cache,cache+0x1400,80) if data[p+8] == 255]
            require(len(players)==1, "Unexpected player cache")
            player = data[players[0]:players[0]+80]
            player[1] = player[9] = player[13] = 0
            player[44:] = bytes(36)
            struct.pack_into("<6H",player,32,5,0,2,5,0,2)
            data[cache:cache+0x1400] = player.ljust(0x1400,b"\0")
        refresh(data, base, (27, 28, 41, 45, 66))
    validate(data, code)
    return bytes(data)


def positioned(code, raw):
    data = bytearray(raw)
    validate(data, code)
    zone, index, event, x, y, height, *_ = BIRDS[code[:3]]
    for base in (0, 0x26000):
        require(data[base+0x19404:base+0x1940e] == data[base+0x23ba4:base+0x23bae] == HAKU,
                "Unexpected player or rival")
        require(struct.unpack_from("<H", data, base+0x19580)[0] == zone, "Not on Route 4")
        require(not any(data[base+FLAGS+flag//8] & 1 << (flag%8) for flag in (902, 2774)),
                "Bird unavailable, check the weekday")
        actors = [p for p in range(base+0x1e200, base+0x1f600, 80)
                  if data[p] and data[p+8] == index and struct.unpack_from("<H", data, p+16)[0] == zone]
        require(len(actors) == 1, "Missing or duplicate Route 4 bird")
        actor = struct.unpack_from("<22H", data, actors[0])
        require(actor[11:13] == (902, event) and actor[19:22] == (x, height, y),
                f"Unexpected Route 4 actor {actor}")
        for offset, value in ((0x86, x), (0x8a, height), (0x8e, y-1 if code.startswith("IRD") else y+1)):
            struct.pack_into("<H", data, base+0x19500+offset, value)
        refresh(data, base, (28,))
    validate(data, code)
    return bytes(data)


def check_rom(code):
    """Verify the event, map actor and both sides of the gate in this revision."""
    from ndspy.rom import NintendoDSRom
    from ndspy.narc import NARC
    from nds_bw_castelia import warp
    rom = NintendoDSRom.fromFile(rom_for(code, int(code.endswith("J"))))
    headers = NARC(rom.getFileByName("a/0/1/2")).files[0]
    maps = NARC(rom.getFileByName("a/1/2/6")).files
    scripts = NARC(rom.getFileByName("a/0/5/6")).files
    zone, idx, event, x, y, height, dex, _, weekday = BIRDS[code[:3]]
    def field(area, offset):
        return struct.unpack_from("<H", headers, 48*area+offset)[0]
    road, entrance = maps[field(zone, 22)], maps[field(51, 22)]
    gate_index = 1 if zone == 326 else 2
    require(warp(entrance, gate_index) == (zone, 5, 4, 1, 3, 1) and
            warp(road, 5) == (51, gate_index, 429, 599, 3, 1), f"{code} gate")
    actor = struct.unpack_from("<18H", road, 8+20*road[4]+36*idx)
    require(actor[0] == idx and actor[4:6] == (902, event)
            and (actor[14], actor[15], actor[17]) == (x, y, height), f"{code} bird")
    script = scripts[field(zone, 6)]
    start = 4 * event + struct.unpack_from("<I", script, 4*(event-1))[0]
    cmd = 0x170 if code.endswith("J") else 0x174
    require(struct.pack("<3H", cmd, dex, 25) in script[start:start+90], f"{code} encounter")
    require(boot_date(code).isoweekday() == weekday
            and struct.pack("<7H", 8, weekday, 17, 1, 16, 2774, 8) in script[:180]
            and struct.pack("<2H", 0x24, 902) in script[:180], f"{code} spawn")
    print(code, dex, boot_date(code))


if __name__ == "__main__":
    for cartridge in CODES:
        check_rom(cartridge)
