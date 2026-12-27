"""Extract Pokémon XD trainer teams and verified field links from retail discs.

Run from the repository root with the US and Japanese images under roms/,
or pass both image paths. The US disc supplies the original English names.
No image contents other than the derived rows are written.
"""
from collections import defaultdict
from pathlib import Path
from struct import iter_unpack, unpack_from
import gzip
import runpy
import sys

from tracker_gc_rooms import ROOMS

ROOT = Path(__file__).resolve().parents[1]
TARGET = ROOT / "assets/ironmon/trainersGXX.gz"
VIRTUAL = TARGET.with_name("virtualGXX.gz")
# The read-only disc and FSYS readers live in the verification module, which
# shares its filename with the room-name table. Keep the two imports distinct.
sys.path.append(str(ROOT / "tests"))
io_gc = runpy.run_path(str(ROOT / "tests/tracker_gc_rooms.py"))
disc_index = io_gc["disc_index"]
member = io_gc["member"]
common_rel = io_gc["common_rel"]
u16 = io_gc["u16"]
NATIONAL = io_gc["NATIONAL"]
DECKS = {1: "Story", 2: "Hundred", 3: "Imasugu", 4: "Virtual", 6: "Colosseum"}
PUSH = 0x02010000
BATTLE = (0x092A0010, 0x06040000)
DIALOGUE = (0x09230049, 0x06040000)


def word(data, pos):
    return unpack_from(">I", data, pos)[0]


def functions(buf):
    """Split the CODE payload using the TCOD function offsets (in words)."""
    assert buf[:4] == b"TCOD" and buf[16:20] == b"FTBL"
    head = 16 + word(buf, 20)
    start = head + word(buf, head + 4)
    assert buf[start:start+4] == b"CODE"
    size = word(buf, start + 20)
    assert size * 4 + 32 <= word(buf, start + 4)
    ins = unpack_from(f">{size}I", buf, start + 32)
    entries = sorted({word(buf, 48 + i*8) for i in range(word(buf, 32))})
    return {a: ins[a:b] for a, b in zip(entries, entries[1:] + [size])}


def invokes(body, pattern):
    return any(body[i:i+len(pattern)] == pattern for i in range(len(body)))


def calls(buf):
    """Immediate battle arguments only, including the two local wrappers.

    It's common for a quest flag, trainer ID or line number to coincide
    with an actual battle number. Neither those nor arbitrary TCOD integers
    should be considered a field link.
    """
    routines = functions(buf)
    for fn in routines.values():
        # The Pyrite rematches first select one of three values in a local
        # variable. Confirm that this exact variable is consumed as battle ID.
        locals_used = {fn[i] for i in range(len(fn)-7)
                       if fn[i] >> 16 == 0x0301 and fn[i+1] == fn[i+3] == PUSH
                       and fn[i+4] in (6, 9) and fn[i+6:i+8] == DIALOGUE}
        for i, op in enumerate(fn[:-2]):
            if op != PUSH:
                continue
            battle = fn[i+1]
            if not 116 <= battle <= 441:
                continue
            following = fn[i+2:i+11]
            if (following[0] >> 24 == 0x11 and following[1:3] == BATTLE
                    and i >= 4 and fn[i-4:i:2] == (PUSH, PUSH)):
                yield battle
            elif (len(following) >= 7 and following[0] == following[2] == PUSH
                  and following[3] in (6, 9) and following[4] >> 24 in (3, 17)
                  and following[5:7] == DIALOGUE):
                yield battle
            elif following[0] >> 16 == 0x0401 and following[0] - 0x01000000 in locals_used:
                yield battle
            else:
                # Verify argument count AND that the called function loads
                # this argument into Battle.start, not another helper.
                for n, call in ((3, 3), (5, 6)):
                    if (len(following) > call+1 and following[call] >> 24 == 7
                            and following[call+1] == 0x06000000 + (n << 16)):
                        if n == 5 and following[:6:2] != (PUSH,) * 3:
                            continue
                        if n == 3 and (following[0] != PUSH or following[2] >> 24 != 3):
                            continue
                        target = routines.get(following[call] & 0xffffff, ())
                        arg = 3 if n == 3 else 4
                        if invokes(target, (0x03010000 + arg, 0x1103002A, *BATTLE)):
                            yield battle


def locations(stream, code, archives, groups, rel):
    index = defaultdict(set)
    stems = {}
    start, stride, field, group, count = io_gc["TABLE"][code]
    for i in range(count):
        pos = start + i * stride
        room = u16(rel, pos + field)
        stem = groups.get(word(rel, pos + group))
        if not room or not stem:
            continue
        stems[room] = stem
        if room >= 500:
            continue
        try:
            script = member(stream, archives, stem, 0x0E)
        except AssertionError as error:
            # Not all rooms have an independent field script.
            if error.args != ((stem, 0x0E, None),):
                raise
            continue
        if script.startswith(b"TCOD"):
            for battle in calls(script):
                index[battle].add(room)

    # Colosseum battles use a separate arena table. For the Realgam arena
    # match its battle-only scene with the corresponding field FSYS stem.
    # Don't guess field rooms for the Orre or roaming Miror B. templates.
    for battle in range(55, 87):
        arena = u16(rel, 0x4020 + 60*battle + 6)
        room = u16(rel, 0xA7B8 + 24*arena + 2)
        if arena == 31:
            assert room == 112 and stems[room] == "M2_earth_colo"
            index[battle].add(room)
        elif arena == 33:
            assert stems[room] == stems[45] + "_bf"
            index[battle].add(45)
        else:
            raise ValueError((battle, arena))

    # 425 is the non-shadow variant of Greevil's rooftop fight. It has no
    # direct script call. Check both the arena and unique scene resource
    # against the pair invoked by the dome script (the stage alone is reused).
    matches = {b for b in range(216, 442) if
               unpack_from(">H4xI", rel, 0x4020 + 60*b + 6) == (46, 62318)}
    assert matches == {401, 402, 425}
    assert index[401] == index[402] == {74}
    assert stems[u16(rel, 0xA7B8 + 24*46 + 2)] == stems[74] + "_bf"
    index[425].add(74)
    return index


def labels(rel):
    at = 0x4E274
    assert rel[at+6:at+8] == b"US"
    offsets = dict(iter_unpack(">II", rel[at+16:at+16+8*u16(rel, at+4)]))

    def lookup(key):
        pos = at + offsets[key]
        if rel[pos:pos+4] == bytes.fromhex("ffff0700"):
            pos += 4
        end = pos
        while u16(rel, end):
            end += 2
        name = rel[pos:end].decode("utf-16be")
        assert name and name.isascii() and name.isprintable()
        return name
    return lookup


def read_deck(stream, archives, name):
    data = member(stream, archives, "deck_archive", 0x34, "DeckData_" + name + ".bin")
    assert data[:4] == b"DECK" and word(data, 4) == len(data)
    return data


def team(deck, shadow, trainer):
    # DTNR uses 6 slot pointers. A set bit selects DDPK, whose level and
    # actual shadow moves replace the DPKM data for the purified Pokémon.
    row = 32 + trainer*56
    party = 16 + word(deck, 20)
    assert deck[16:20] == b"DTNR" and trainer < word(deck, 24)
    assert deck[party:party+4] == b"DPKM"
    for slot, ref in enumerate(unpack_from(">6H", deck, row+28)):
        if not ref:
            continue
        dark = ref if deck[row+4] & (1 << slot) else 0
        if dark:
            assert shadow[16:20] == b"DDPK" and dark < word(shadow, 24)
            at = 32 + dark*24
            ref = u16(shadow, at+6)
        assert 0 < ref < word(deck, party+8)
        p = party + 16 + 32*ref
        dex = NATIONAL[u16(deck, p)]
        level = shadow[at+2] if dark else deck[p+2]
        item = u16(deck, p+4)
        moves = unpack_from(">4H", shadow, at+12) if dark else unpack_from(">4H", deck, p+20)
        assert 1 <= dex <= 386 and 1 <= level <= 100 and any(moves)
        assert all(not move or (356 <= move <= 373 if dark else move <= 354) for move in moves)
        yield dex, level, item, dark, *moves


def routes(battle, rooms):
    for area, sources in ROOMS["GXX"].items():
        if not any(number in rooms for number, _ in sources):
            continue
        # Outdoor rooms include several unrelated parts of town. For
        # narrower route labels, require the corresponding shadow encounter.
        if area == "ONBS · Roof" and battle != 288:  # Feldas
            continue
        if area == "Gateon Port · Across Bridge" and battle != 219:  # Cyle
            continue
        if area == "Phenac City · Stadium (Outside)" and battle != 299:  # Greck
            continue
        yield area


def participants(rel):
    for battle in range(13, 442):
        # 1-11 use Sample. 12 is Bingo. Story scenes 217 and 350 pit two
        # preset trainers against each other with no player side.
        at = 0x4020 + battle*60
        if u16(rel, at+28):
            assert battle in (217, 350)
            continue
        deck_id, trainer = unpack_from(">HH", rel, at+36)
        yield battle, deck_id, trainer


def overrides(rel):
    # The field at +8 in a live battle can select the virtual table. Zero
    # leaves the original battle in effect, so row zero is not an override.
    # Each row has the player's deck/trainer at +8 and the opponent at +12.
    # Use the row number for lookup, not the DTNR number or an assumed
    # ordering (CD 32 refers to trainer 72, CD 33 to trainer 66).
    for index in range(1, 68):
        deck, trainer = unpack_from(">HH", rel, 0x3030 + index*60 + 12)
        assert deck == 4
        if not trainer:
            assert 51 <= index <= 55
            continue
        yield 1000 + index, deck, trainer


def extract(path, virtual=False):
    with path.open("rb") as stream:
        code = stream.read(4).decode("ascii")
        _, groups, archives = disc_index(stream)
        rel = common_rel(stream)
        rooms = {} if virtual else locations(stream, code, archives, groups, rel)
        decks = {k: read_deck(stream, archives, v) for k, v in DECKS.items() if not virtual or k == 4}
        shadow = read_deck(stream, archives, "DarkPokemon")
    lookup = labels(rel) if code == "GXXE" else lambda k: k
    for battle, deck_id, trainer in (overrides(rel) if virtual else participants(rel)):
        deck = decks[deck_id]
        assert word(deck, 8) == deck_id
        row = 32 + trainer*56
        if battle in (401, 402, 425):
            assert deck.startswith(b"D6_999_", deck.index(b"DSTR") + 16 + u16(deck, row))
        name = lookup(u16(deck, row+6))
        title = lookup(word(rel, 0xEA44 + 12*deck[row+5]))
        party = tuple(team(deck, shadow, trainer))
        assert 1 <= len(party) <= 6
        fields = sorted(rooms.get(battle, ()))
        if deck_id in (1, 2):
            assert fields, (code, battle)
        yield battle, trainer, fields, list(routes(battle, fields)), name, title, party, deck_id


def render(paths, virtual=False):
    discs = {}
    for path in paths:
        with path.open("rb") as stream:
            code = stream.read(4)
        if code in (b"GXXJ", b"GXXE"):
            discs[code] = path
    if len(discs) != 2:
        raise ValueError("Both Japanese and US Pokémon XD ISO images are required")
    rows = []
    for en, jp in zip(extract(discs[b"GXXE"], virtual), extract(discs[b"GXXJ"], virtual), strict=True):
        assert en[:4] == jp[:4] and en[6:] == jp[6:], (en, jp)
        battle, trainer, rooms, areas, name, title, party, deck_id = en
        fields = [str(battle), str(trainer), ",".join(map(str, rooms)), "|".join(areas), name, title,
                  "|".join(" ".join(map(str, mon)) for mon in party)]
        if deck_id != 1:
            fields.append(str(deck_id))
        rows.append("\t".join(fields))
    return ("\n".join(rows) + "\n").encode("utf8")


if __name__ == "__main__":
    source = [Path(p) for p in sys.argv[1:]] or list(Path("roms").rglob("*.iso"))
    for target in (TARGET, VIRTUAL):
        data = render(source, virtual=target == VIRTUAL)
        if not target.exists() or gzip.decompress(target.read_bytes()) != data:
            with target.open("wb") as raw, gzip.GzipFile(filename="", fileobj=raw, mode="wb", mtime=0) as out:
                out.write(data)
        print(target.name, len(data.splitlines()), "battles")
