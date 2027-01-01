"""In-memory Nacrene Museum fixtures for B2/W2. No emulator or file writes.

prepare(code, dex) returns a private battery one step south of the door.
Enter facing north, walk to the right counter, and talk to the scientist.
The two source saves have already completed the first visit. They exercise
the normal hand-in, not Lenora's tour or a deferred pickup with a full party.
"""
import hashlib
import struct

from ndspy.fnt import load as load_names
from ndspy.narc import NARC

from nds_acceptance import FOSSILS5, ROOT
from nds_bw2_birds import HAKU, SOURCES, TABLE, crc, refresh, validate
from nds_bw2_route import CODES, require, rom_for
from nds_bw_castelia import warp


ITEMS = dict(zip(FOSSILS5, (101, 102, 103, 99, 100, 105, 104, 572, 573), strict=True))
SAVES = {"IRE": ("POKEMON_B2_IREJ01_01.sav", 4), "IRD": ("POKEMON_W2_IRDJ01_00.sav", 3)}
STREET, MUSEUM = 16, 17
X, Y = 644, 582
BASES = (0, 0x26000)


def _fossils(data, base):
    bag = data[base+0x18400:base+0x18dec]
    return [(item, qty) for item, qty in struct.iter_unpack("<HH", bag) if item in ITEMS.values()]


def prepare(code, dex):
    require(code in CODES and dex in ITEMS, "Expected a B2/W2 fossil")
    name, count = SAVES[code[:3]]
    source = (ROOT / "dist/saves/NDS" / name).read_bytes()
    require(hashlib.sha256(source).hexdigest() == SOURCES[code[:3]][0], "Unexpected input battery")
    validate(source, code)
    data = bytearray(source)
    for base in BASES:
        party = base + 0x18e00
        tag = base + TABLE + 52
        require(data[party+4] == count < 6 and
                crc(data, party, 0x534) == data[party+0x536:party+0x538] == data[tag:tag+2],
                "Wrong party size or checksum")
        work = base + 0x1ff00
        require(struct.unpack_from("<H", data, work+2*0x7c)[0] == 1 and
                struct.unpack_from("<H", data, work+2*0x17a)[0] == 0,
                "Expected completed tour and no pending fossil")
        slot = base + 0x18400 + 18*4
        require(not _fossils(data, base) and not any(data[slot:slot+4]), "Unexpected bag contents")
        struct.pack_into("<HH", data, slot, ITEMS[dex], 1)
        data[base+0x19404:base+0x19414] = HAKU.ljust(16, b"\0")
        data[base+0x23ba4:base+0x23bb2] = HAKU.ljust(14, b"\0")

        # Discard the previous map's actors (including the B2 rail state).
        # Keep the original protagonist's model. The museum warp spawns its
        # own staff and runs its normal entrance scripts.
        pos = base + 0x19500
        x, y = X*0x10000 + 0x8000, Y*0x10000 + 0x8000
        struct.pack_into("<H", data, pos+4, STREET)
        struct.pack_into("<4I", data, pos+0x0c, 0, x, 0, y)
        struct.pack_into("<4I", data, pos+0x80, STREET, x, 0, y)
        data[pos+0x9a] = 0
        cache = base + 0x1e200
        players = [p for p in range(cache, cache+0x1400, 80) if data[p+8] == 255]
        require(len(players) == 1, "Unexpected player cache")
        actor = data[players[0]:players[0]+80]
        actor[1] = actor[9] = actor[13] = actor[14] = 0
        actor[44:] = bytes(36)
        struct.pack_into("<6H", actor, 32, X, 0, Y, X, 0, Y)
        data[cache:cache+0x1400] = actor.ljust(0x1400, b"\0")
        refresh(data, base, (25, 27, 28, 41, 66))
        require(_fossils(data, base) == [(ITEMS[dex], 1)] and
                data[party:party+0x534] == source[party:party+0x534] and
                data[work:work+0x4e0] == source[work:work+0x4e0], "Bad museum copy")
    validate(data, code)
    return bytes(data)


def check_rom(code):
    """Inspect map, event and item tables in-place using only the needed NARCs."""
    require(code in CODES, "Unknown ROM")
    with rom_for(code, int(code.endswith("J"))).open("rb") as rom:
        rom.seek(0x40)
        offset, length, fat, _ = struct.unpack("<4I", rom.read(16))
        rom.seek(offset)
        names = load_names(rom.read(length))

        def files(name):
            rom.seek(fat + 8*names.idOf(name))
            start, end = struct.unpack("<2I", rom.read(8))
            rom.seek(start)
            return NARC(rom.read(end-start)).files

        headers = files("a/0/1/2")[0]
        maps = files("a/1/2/6")
        scripts = files("a/0/5/6")

    def field(zone, offset):
        return struct.unpack_from("<H", headers, zone*48+offset)[0]

    street = maps[field(STREET, 22)]
    museum = maps[field(MUSEUM, 22)]
    require(warp(street, 11) == (MUSEUM, 0, X, Y-1, 1, 1) and
            warp(museum, 0) == (STREET, 11, 11, 28, 3, 1), f"{code} museum entrance")
    actors = [struct.unpack_from("<18H", museum, 8+20*museum[4]+36*i) for i in range(museum[5])]
    require([(a[4], a[6], a[14], a[15]) for a in actors if a[5] == 10280] == [(0, 2, 15, 25)],
            f"{code} scientist")
    tour = scripts[field(MUSEUM, 6)]
    require(struct.pack("<3H", 0x28, 0x407c, 1) in tour and
            all(struct.pack("<3H", 0x2a, 0x8000, item) in tour for item in (572, 573)),
            f"{code} tour and fossil choice")
    lab = scripts[1253]
    shift = 0 if code.endswith("J") else 4
    require(struct.pack("<4H", 0xb2+shift, 0x8022, 1, 0x8010) in lab and
            struct.pack("<5H", 0x108+shift, 0x8010, 0x8023, 0, 25) in lab and
            struct.pack("<4H", 9, 0x8027, 8, 6) in lab and
            struct.pack("<3H", 0x29, 0x417a, 0x8022) in lab and
            struct.pack("<3H", 0x28, 0x417a, 0) in lab, f"{code} gift or deferred pickup")
    for dex, item in ITEMS.items():
        check = struct.pack("<7H", 0x28, 0x8028, item, 0xb4+shift, 0x8028, 1, 0x8010)
        case = struct.pack("<7HBI3H", 9, 0x8022, 8, item, 17, 1, 31, 255, 12, 40, 0x8023, dex)
        require(lab.count(check) == lab.count(case) == 1, f"{code} fossil {item} -> {dex}")


if __name__ == "__main__":
    for cartridge in CODES:
        check_rom(cartridge)
        for species in FOSSILS5:
            prepare(cartridge, species)
        print(cartridge, "entrance, scientist, 9 conversions and 9 battery copies checked")
