"""Extract Colosseum opponents from read-only GC6E and GC6J discs.

Run python -B tools/tracker_gc6_teams.py [GC6E.iso GC6J.iso]. The US message
table supplies the names. Both discs must agree on the scripts and parties.
"""
from collections import defaultdict
import gzip
from pathlib import Path
import re
from runpy import run_path
from struct import iter_unpack, pack, unpack_from
import sys

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "assets" / "ironmon"
sys.path.insert(0, str(ROOT / "tests"))
sys.path.insert(0, str(ROOT / "tools"))
# The room verifier already provides a read-only FST, FSYS and LZSS reader.
disc = run_path(str(ROOT / "tests" / "tracker_gc_rooms.py"))
from tracker_evolutions_gc import NATIONAL, common_rel
from tracker_gc_rooms import ROOMS


def u16(data, pos):
    return unpack_from(">H", data, pos)[0]


def u32(data, pos):
    return unpack_from(">I", data, pos)[0]


def tables(rel):
    """Resolve common_rel symbols by relocation, checking each row count."""
    pos = u32(rel, 0x24) + 8
    offsets = []
    for _ in range(52):
        assert rel[pos+2] == 6 and rel[pos+3] in (3, 4)
        offsets.append(u32(rel, 0x4C + 8*rel[pos+3]) + u32(rel, pos+4))
        pos += 16
    for index, count in ((14, 196), (24, 41), (28, 50), (44, 820), (48, 5510), (50, 566)):
        assert u32(rel, offsets[index+1]) == count
    return offsets


def english(rel):
    base = 0x59890
    assert rel[base+6:base+8] == b"US"
    end = base + 16 + 8*u16(rel, base+4)
    indices = dict(iter_unpack(">II", rel[base+16:end]))

    def string(key):
        start = base + indices[key]
        # SHADY GUY copies the player's name at runtime.
        if rel[start:start+3] == b"\xff\xff\x2b":
            return ""
        value = rel[start:start+80].decode("utf-16be", "replace").split("\0", 1)[0]
        assert value.isascii() and value.isprintable()
        return value

    return string


def field_scripts(stream, rel, base):
    _, groups, archives = disc["disc_index"](stream)
    scripts = {}
    for pos in range(base, base + 76*196, 76):
        room = u16(rel, pos + 14)
        # Four arenas get the battle roster from their entry halls.
        if not 0 < room < 200 or room in (14, 35, 63, 64, 126, 143):
            continue
        stem = groups[u32(rel, pos + 4)]
        scripts[room] = disc["member"](stream, archives, stem, 14)
    assert len(scripts) == 130
    return scripts


# Match complete 2/4-argument calls. 0x66 and 0x98 are also used as
# unrelated literals. In particular, the arena menus have 0x98 accesses.
DIRECT = re.compile(
    rb"\x10\x42\x00\x01\x08\x02\x00\x00\x00[\x66\x98]\x08\x02(....)"
    rb"(?:\x25\x00\x01\x00\x02|(?:\x08\x02\x00\x00\x00[\x00\x01]){2}\x25\x00\x01\x00\x04)"
    rb"\x03\x82\x00\x01", re.S)
ASSIGN = re.compile(rb"\x08\x02(....)\x1f\x82\x02\x03\x82\x00\x01", re.S)


def assigned(script):
    return [int.from_bytes(value, "big") for value in ASSIGN.findall(script)]


def encounter_rooms(scripts, rel, offsets):
    linked = defaultdict(set)
    for room, script in scripts.items():
        for arg in DIRECT.findall(script):
            battle = int.from_bytes(arg, "big")
            if 0 < battle < 566:
                linked[battle].add(room)

    # Mt. Battle has a shared script template with a duplicate KISON
    # constant in all ten areas. Only the local roster identifies which
    # area has his encounter. The final trainer uses a separate scene.
    assert linked.pop(211) == set(range(76, 96, 2))
    for room in range(76, 96, 2):
        roster = [n for n in assigned(scripts[room]) if 204 <= n <= 212 or 220 <= n < 319]
        start = 220 + (room-76)*5
        assert roster == list(range(start, min(start+10, 319))) + (list(range(204, 213)) if room == 76 else [])
        for battle in roster:
            linked[battle].add(room)

    # Six Realgam Tower battles. The script passes both alternatives
    # followed by the flag recording whether the shadow was snagged.
    for slot in range(6):
        first = 431 + 2*slot
        pair = pack(">HIHIHI", 0x802, first, 0x802, first+1, 0x802, 0x874+slot)
        assert pair + bytes.fromhex("040000001000000003038100") in scripts[118]
        linked[first].add(118)
        linked[first+1].add(118)

    # Each hall's script constructs a table of 4 opponents per tournament.
    # Cross-reference the battle's arena to include the arena itself, too.
    # Pyrite 189-192 and Under 361-364 are unused placeholder tournaments.
    for hall, arena, count in ((13, 14, 16), (120, 35, 20), (121, 63, 16), (125, 64, 20)):
        roster = assigned(scripts[hall])[:count]
        assert len(set(roster)) == count
        alternatives = [i for i, rooms in linked.items() if hall in rooms]
        for battle in roster + alternatives:
            index = u16(rel, offsets[50] + 56*battle + 4)
            assert index < 50 and u16(rel, offsets[28] + 24*index + 2) == arena
            linked[battle].update((hall, arena))

    # Eagun vs Skrub is a cutscene. Neither trainer is the player.
    assert linked.pop(525) == {39}
    assert u16(rel, offsets[50] + 56*525 + 24) == 780
    return linked


def extract(path):
    with path.open("rb") as stream:
        code = stream.read(4).decode("ascii", "replace")
        if code not in ("GC6E", "GC6J"):
            return None
        rel = common_rel(stream)
        offsets = tables(rel)
        scripts = field_scripts(stream, rel, offsets[14])
    labels = english(rel) if code == "GC6E" else None
    rows, names = {}, {}
    for battle, rooms in sorted(encounter_rooms(scripts, rel, offsets).items()):
        pos = offsets[50] + 56*battle
        assert rel[pos] in (1, 2, 3, 5, 6, 7, 8, 9)
        assert [u16(rel, pos+n) for n in (24, 40, 48)] == [1, 0, 0]
        trainer = u16(rel, pos + 32)
        assert trainer < 820
        row = offsets[44] + 52*trainer
        role, first = u16(rel, row + 2), u16(rel, row + 4)
        assert role < 41 and first + 6 <= 5510
        if labels:
            names[battle] = labels(u32(rel, row+8)), labels(u32(rel, offsets[24]+12*role+4))
        team = []
        for index in range(first, first+6):
            p = offsets[48] + 80*index
            species = u16(rel, p+10)
            if not species:
                continue
            item = u16(rel, p+18)
            moves = [u16(rel, p+step) for step in (54, 62, 70, 78)]
            assert max(moves) <= 354
            # Preserve the original move slots, not transient shadow moves.
            team.append((NATIONAL[species], rel[p+4], 0 if item == 0xFFFF else item, rel[p+3], *moves))
        assert team
        rows[battle] = trainer, role, sorted(rooms), team
    return code, rows, names


def route_labels(rows, names):
    """Identify subareas by the shadow species and level within the room.

    Link variants without a shadow only to an unambiguous match for the
    same trainer/class in that room. Leave unrelated encounters unlabelled.
    """
    route_pairs = defaultdict(set)
    with gzip.open(ASSETS / "wildGC6.gz", "rt", encoding="utf8") as source:
        for line in source:
            row = line.rstrip("\n").split("\t")
            if row[0] == "A":
                area = row[1]
            elif row[2].startswith("Snag"):
                route_pairs[area].add((int(row[3]), int(row[4])))
    by_room = defaultdict(set)
    for area, entries in ROOMS["GC6"].items():
        for room, _ in entries:
            by_room[room].add(area)
    by_name = defaultdict(set)
    labels = {}
    for battle, (_, _, rooms, team) in rows.items():
        # Room 76 hosts floors 1-10 but only 10F has a route entry.
        if 76 in rooms and battle not in (213, 229, 544):
            continue
        candidates = set().union(*(by_room[r] for r in rooms))
        if len(candidates) > 1:
            shadows = {(p[0], p[1]) for p in team if p[3]}
            candidates = {area for area in candidates if shadows & route_pairs[area]}
        if len(candidates) == 1:
            labels[battle] = next(iter(candidates))
            by_name[tuple(rooms), names[battle]].update(candidates)
    for battle, (_, _, rooms, _) in rows.items():
        candidates = by_name[tuple(rooms), names[battle]]
        if len(candidates) == 1:
            labels.setdefault(battle, next(iter(candidates)))
    return labels


def render(rows, names):
    labels = route_labels(rows, names)
    lines = []
    for battle, (trainer, _, rooms, team) in rows.items():
        party = "|".join(" ".join(map(str, mon)) for mon in team)
        lines.append("\t".join((str(battle), str(trainer), ",".join(map(str, rooms)),
                                labels.get(battle, ""), *names[battle], party)) + "\n")
    return "".join(lines).encode("utf8")


def crosscheck(paths):
    games = {}
    for path in paths:
        result = extract(path)
        if result:
            code, rows, names = result
            games[code] = rows, names
    if games.keys() != {"GC6E", "GC6J"}:
        raise ValueError("Both GC6E and GC6J images are required")
    rows, names = games["GC6E"]
    assert rows == games["GC6J"][0] and len(rows) == 467
    return render(rows, names)


if __name__ == "__main__":
    paths = [Path(path) for path in sys.argv[1:]] or (ROOT / "roms").rglob("*.iso")
    payload = crosscheck(paths)
    (ASSETS / "trainersGC6.gz").write_bytes(gzip.compress(payload, mtime=0))
    print("GC6E/GC6J", len(payload.splitlines()), "opponents")
