"""Name field rooms of trainers with no precise route, using both retail discs.

Run python -B tools/tracker_gc_room_names.py [paths to GC6E/GC6J/GXXE/GXXJ]
after generating both trainers*.gz. Pass --check to verify the shipped TSVs.
"""
from pathlib import Path
import gzip
from runpy import run_path
from struct import iter_unpack, unpack_from
import sys

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "assets" / "ironmon"
sys.path.append(str(ROOT / "tests"))
disc = run_path(str(ROOT / "tests" / "tracker_gc_rooms.py"))
u16 = disc["u16"]

# common_rel message table, language marker, message ID within each room.
MESSAGES = {
    "GC6E": (0x59890, b"US", 36),
    "GC6J": (0x04580, b"\0\1", 36),
    "GXXE": (0x4E274, b"US", 24),
    "GXXJ": (0x4D028, b"JP", 28),
}


def needed(game):
    # A shared room can already have precise labels for other trainers.
    # Do not give those labels to opponents elsewhere in the same room.
    rooms = set()
    with gzip.open(ASSETS / f"trainers{game}.gz", "rt", encoding="utf8") as source:
        for line in source:
            _, _, ids, area, _ = line.split("\t", 4)
            if ids and not area:
                rooms.update(map(int, ids.split(",")))
    return rooms


def read_rooms(path, required):
    with path.open("rb") as stream:
        code = stream.read(4).decode("ascii", "replace")
        if code not in MESSAGES:
            return None
        _, groups, _ = disc["disc_index"](stream)
        rel = disc["common_rel"](stream)
    base, lang, key_offset = MESSAGES[code]
    assert rel[base+6:base+8] == lang
    end = base + 16 + 8*u16(rel, base+4)
    offsets = dict(iter_unpack(">II", rel[base+16:end]))

    def label(key):
        start = base + offsets[key]
        stop = start
        while u16(rel, stop):
            stop += 2
        value = rel[start:stop].decode("utf-16be")
        assert value and value.isprintable() and value.isascii() == code.endswith("E")
        return value

    start, stride, field, group, count = disc["TABLE"][code]
    rooms = {}
    for pos in range(start, start + count*stride, stride):
        room = u16(rel, pos+field)
        if room not in required[code[:3]]:
            continue
        assert room not in rooms
        resource = unpack_from(">I", rel, pos+group)[0]
        key = unpack_from(">I", rel, pos+key_offset)[0]
        # GC6J uses a second copy of the same Japanese Mt. Battle label.
        # On GC6E that key belongs to MATTLE, not the area.
        if code == "GC6J" and key == 0x12AD:
            assert label(key) == label(0xDBB) == "バトルやま"
            key = 0xDBB
        rooms[room] = resource, groups[resource], key, label(key)
    assert rooms.keys() == required[code[:3]]
    return code, rooms


def crosscheck(paths):
    required = {game: needed(game) for game in ("GC6", "GXX")}
    discs = {}
    for path in paths:
        result = read_rooms(path, required)
        if result:
            code, rooms = result
            discs[code] = rooms
    if discs.keys() != MESSAGES.keys():
        raise ValueError("Missing discs: " + ", ".join(sorted(MESSAGES.keys() - discs.keys())))
    for game, ids in required.items():
        en, jp = discs[game+"E"], discs[game+"J"]
        for room in ids:
            assert en[room][:3] == jp[room][:3], (game, room, en[room], jp[room])
        text = "".join(f"{room}\t{en[room][3]}\n" for room in sorted(ids))
        yield game, text.encode("utf8")


if __name__ == "__main__":
    paths = [Path(arg) for arg in sys.argv[1:] if arg != "--check"] or (ROOT / "roms").rglob("*.iso")
    for game, payload in crosscheck(paths):
        target = ASSETS / f"rooms{game}.txt"
        if "--check" in sys.argv:
            assert target.read_text(encoding="utf8") == payload.decode("utf8")
        else:
            target.write_bytes(payload)
        print(game, len(payload.splitlines()), "room names verified on US and Japanese discs")
