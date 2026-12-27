"""Verify Orre room IDs and current-room readers against unmodified local discs."""
from collections import Counter
import gzip
from pathlib import Path
from struct import iter_unpack, pack, unpack, unpack_from
import sys

from tracker_evolutions_gc import NATIONAL, common_rel

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from tracker_gc_rooms import ROOMS, room_ids


# common_rel offset, stride, room field, FSYS group field, count.
TABLE = {
    "GC6J": (0x1021C, 76, 14, 4, 196),
    "GC6E": (0x8D540, 76, 14, 4, 196),
    "GXXJ": (0x12B60, 48, 2, 4, 286),
    "GXXE": (0x12BCC, 64, 2, 44, 286),
}


def disc_index(stream):
    stream.seek(0x420)
    dol, table, size = unpack(">III", stream.read(12))
    stream.seek(dol)
    program = stream.read(table - dol)
    fst = stream.read(size)
    end = unpack_from(">I", fst, 8)[0] * 12
    groups, archives = {}, {}
    for key, start, length in iter_unpack(">III", fst[12:end]):
        if key >> 24:
            continue
        name = fst[end + key:fst.index(0, end + key)]
        if not name.endswith(b".fsys"):
            continue
        stream.seek(start)
        tag, _, group = unpack(">4sII", stream.read(12))
        if tag == b"FSYS" and group:
            stem = name[:-5].decode("ascii")
            groups[group] = stem
            archives[stem] = (start, length)
    return program, groups, archives


def member(stream, archives, stem, kind, key=None):
    start, length = archives[stem]
    stream.seek(start)
    fsys = stream.read(length)
    table, names, end = unpack_from(">III", fsys, 0x40)
    for i, name in enumerate(fsys[names:end].split(b"\0")[:unpack_from(">I", fsys, 12)[0]]):
        if name != (key or stem).encode("ascii"):
            continue
        header = unpack_from(">I", fsys, table + 4*i)[0]
        resource, offset, size = unpack_from(">III", fsys, header)
        if (resource >> 8) & 255 != kind:
            continue
        if fsys[offset:offset+4] != b"LZSS":
            return fsys[offset:offset+size]
        length, packed = unpack_from(">II", fsys, offset+4)
        assert length == size
        src = iter(fsys[offset+16:offset+packed])
        out = bytearray()
        while len(out) < size:
            flags = next(src)
            for bit in range(8):
                if len(out) >= size:
                    break
                a = next(src)
                if flags & (1 << bit):
                    out.append(a)
                else:
                    b = next(src)
                    distance = (len(out) - 18 - a - ((b & 240) << 4)) % 4096 or 4096
                    for _ in range(3 + (b & 15)):
                        out.append(out[-distance] if distance <= len(out) else 0)
        assert len(out) == size
        return out
    raise AssertionError((stem, kind, key))


def u16(buf, pos):
    return unpack_from(">H", buf, pos)[0]


def check_colosseum(stream, archives, code, rel, entries):
    # common_rel symbols 44, 48, 50. The same species can appear again in
    # a rematch. Resolve the first encounter from the room script instead.
    trainers, party, battles = ((0x15BAC, 0x22B04, 0x8E4E4) if code == "GC6J" else
                                (0x92ED0, 0x9FE28, 0x10B808))
    for area, room, call, battle, trainer, dex in (
        ("Pyrite Cave · Outside", 15, 0x98, 132, 130, 211),
        ("Pyrite Cave · South Sewers", 29, 0x66, 155, 153, 206),
        ("Pyrite Cave · B1F", 31, 0x66, 141, 139, 307),
        ("Pyrite Cave · B1F (Post Sewers)", 32, 0x66, 152, 150, 333),
        ("Mt. Battle · 10F", 76, 0x98, 213, 211, 244),
        ("The Under · TV Studio", 55, 0x98, 328, 326, 245),
        ("Snagem Hideout · 1F", 132, 0x98, 104, 102, 193),
        ("Snagem Hideout · 1F", 133, 0x98, 334, 332, 207),
        ("Snagem Hideout · 1F", 134, 0x98, 340, 338, 221),
        ("Snagem Hideout · 2F", 132, 0x98, 462, 460, 235),
        ("Snagem Hideout · 2F", 133, 0x98, 428, 426, 227),
        ("Shadow Pokémon Lab · B1F", 67, 0x98, 383, 381, 190),
        ("Shadow Pokémon Lab · B1F", 68, 0x98, 394, 392, 329),
        ("Shadow Pokémon Lab · B2F", 67, 0x98, 389, 387, 205),
        ("Shadow Pokémon Lab · B2F", 69, 0x98, 398, 396, 168),
    ):
        script = member(stream, archives, dict(ROOMS["GC6"][area])[room], 0x0E)
        assert pack(">HIHI", 0x0802, call, 0x0802, battle) in script
        assert u16(rel, battles + 56*battle + 32) == trainer
        first = u16(rel, trainers + 52*trainer + 4)
        slots = [party + 80*(first+i) for i in range(6)]
        matched = {(NATIONAL[u16(rel, p+10)], rel[p+4]) for p in slots} & entries[area]
        assert any(mon == dex for mon, _ in matched)
    if code == "GC6E":
        text = member(stream, archives, ROOMS["GC6"]["Mt. Battle · 100F"][0][1], 10)
        for label in ("final trainer", "100-Straight Win"):
            assert label.encode("utf-16be") in text


def check_xd(stream, archives, rel, entries):
    # Deck 1 = Story. DTNR slot flags select the shadow deck, whose levels
    # and pointers to DPKM differ from direct, non-shadow party slots.
    story = member(stream, archives, "deck_archive", 0x34, "DeckData_Story.bin")
    dark = member(stream, archives, "deck_archive", 0x34, "DeckData_DarkPokemon.bin")
    assert story[16:20] == b"DTNR" and story[0x3318:0x331C] == b"DPKM"
    assert story[0xB738:0xB73C] == b"DSTR" and dark[16:20] == b"DDPK"
    for area, room, battle, trainer, key in (
        ("Cipher Lab · B2F", 10, 256, 49, "D1_115_d_01"),
        ("Cipher Lab · B1F", 9, 257, 50, "D1_113_d_01"),
        ("Cipher Lab · B1F", 8, 264, 57, "D1_107_d_01"),
        ("ONBS · Roof", 119, 288, 86, "M2_309_d_01"),
        ("ONBS · 4F", 111, 289, 87, "M2_310_d_01"),
        ("Phenac City · Stadium (Outside)", 100, 299, 97, "M1_209_d_01"),
        ("Phenac City · Stadium", 107, 303, 101, "M1_217_d_01"),
        ("Cipher Key Lair · 5F", 69, 367, 165, "D5_666_d_01"),
        ("Citadark Isle · Outside", 88, 370, 168, "D6_101_d_01"),
    ):
        script = member(stream, archives, dict(ROOMS["GXX"][area])[room], 0x0E)
        assert script.startswith(b"TCOD") and pack(">II", 0x02010000, battle) in script
        assert unpack_from(">HH", rel, 0x4020 + 60*battle + 36) == (1, trainer)
        row = 0x20 + 56*trainer
        assert story.startswith(key.encode("ascii")+b"\0", 0xB748 + u16(story, row))
        party = set()
        for i in range(6):
            if story[row+4] & (1 << i):
                p = 0x20 + 24*u16(story, row+28+2*i)
                dex = NATIONAL[u16(story, 0x3328 + 32*u16(dark, p+6))]
                party.add((dex, dark[p+2]))
        assert party and party <= entries[area]


def check_program(code, dol, stride):
    # Extract r13 from the DOL startup function. Offsets below are DOL file
    # offsets. Branches used here are all within the same executable section.
    def word(at):
        return unpack_from(">I", dol, at)[0]

    def call(at):
        ins = word(at)
        assert ins & 0xFC000003 == 0x48000001
        return at + (ins & 0x1FFFFFC) - (ins & 0x2000000)

    assert word(0x334) >> 16 == 0x3DA0 and word(0x338) >> 16 == 0x61AD
    sda = ((word(0x334) & 0xFF) << 16) | (word(0x338) & 0xFFFF)
    if code.startswith("GC6"):
        # The scene transition stores -1, then the new scene, into one global.
        at = dol.index(bytes.fromhex("3800ffff 907f0010 900d"))
        assert word(at + 12) == 0x38000003 and word(at + 20) >> 16 == 0x938D
        assert word(at + 8) & 0xFFFF == word(at + 20) & 0xFFFF
        return sda + unpack_from(">h", dol, at + 10)[0]

    # The room lookup scans rows for a matching unsigned halfword at +2.
    # Its caller passes the result of the current-room getter directly.
    loop = dol.index(bytes.fromhex("a0050002 7c001840 4082000c 7ca32b78 4e800020"))
    assert word(loop + 20) == 0x38A50000 + stride
    lookup = loop - 24
    assert call(lookup - 20) == lookup
    get = call(call(lookup - 24) + 12)
    assert word(get + 12) >> 16 == 0x806D
    root = sda + unpack_from(">h", dol, get + 14)[0]
    obj = call(get + 16)
    assert word(obj + 12) == 0x80630004  # obj->stack
    active = call(obj + 16)
    entry = call(call(active + 12) + 12)
    assert dol[entry:entry+20] == bytes.fromhex(
        "80030004 80630000 1c000224 7c630214 4e800020")  # rows + index * 0x224
    room = call(active + 16)
    assert dol[room:room+8] == bytes.fromhex("80630004 4e800020")
    # Four entries allocated during scene manager initialization.
    init = dol.index(bytes.fromhex("38600004 38800010 38a00010 38c00010"))
    setup = call(init + 16)
    assert word(setup + 0x4C) == 0x900D0000 + (word(get + 12) & 0xFFFF)
    allocate = call(call(setup + 0x5C) + 0xA8)
    assert word(allocate + 0x28) == 0x1C7F0224
    return root


def check_disc(path):
    with path.open("rb") as stream:
        code = stream.read(4).decode("ascii", "replace")
        if code not in TABLE:
            return None
        dol, groups, archives = disc_index(stream)
        rel = common_rel(stream)
    game = code[:3]
    start, stride, field, group, count = TABLE[code]
    ram = check_program(code, dol, stride)
    assert ram == dict(GC6J=0x4641E8, GC6E=0x478B18, GXXJ=0x4C8640, GXXE=0x4EB150)[code]
    files = {}
    for i in range(count):
        row = start + i * stride
        room = unpack_from(">H", rel, row + field)[0]
        if not room:
            continue
        fsys = unpack_from(">I", rel, row + group)[0]
        assert room not in files
        files[room] = groups.get(fsys)
        if code == "GXXE" and room in (90, 91, 92):
            # Check actual English names too. A/B/C alone do not identify terrain.
            name_id = unpack_from(">I", rel, row + 24)[0]
            msg = 0x4E274
            assert rel[msg+6:msg+8] == b"US"
            entries = unpack_from(">H", rel, msg + 4)[0]
            table = dict(iter_unpack(">II", rel[msg+16:msg+16+entries*8]))
            expected = ("ROCK", "OASIS", "CAVE")[room - 90]
            assert rel.startswith((expected+"\0").encode("utf-16be"), msg + table[name_id])
    assert len(files) == (195 if game == "GC6" else 283)
    rows, entries = [], {}
    with gzip.open(f"assets/ironmon/wild{game}.gz", "rt", encoding="utf8") as stream:
        for line in stream:
            row = line.rstrip("\n").split("\t")
            if row[0] == "A":
                rows.append(row)
                entries[row[1]] = set()
            else:
                entries[rows[-1][1]].add((int(row[3]), int(row[4])))
    assert ROOMS[game].keys() == entries.keys()
    with path.open("rb") as stream:
        if game == "GC6":
            check_colosseum(stream, archives, code, rel, entries)
        else:
            check_xd(stream, archives, rel, entries)
    used = Counter()
    for row in rows:
        assert row[3] == room_ids(game, row[1])
        for room, name in ROOMS[game].get(row[1], ()):
            assert files[room] == name, (code, room, name, files[room])
            used[room] += 1
    shared = {3:3, 15:3, 67:2, 132:2, 133:2} if game == "GC6" else {}
    assert {k:v for k,v in used.items() if v>1} == shared
    print(code, hex(ram), len(files), "room IDs,", len(used), "linked rooms,",
          f"{len(ROOMS[game])}/{len(rows)} route sections")
    return code


if __name__ == "__main__":
    paths = [Path(x) for x in sys.argv[1:]] or Path("roms").rglob("*.iso")
    seen = {code for path in paths if (code := check_disc(path))}
    if not seen:
        raise SystemExit("No supported GameCube images")
