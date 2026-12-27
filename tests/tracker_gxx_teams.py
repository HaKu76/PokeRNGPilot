"""Check the packaged XD teams, then reproduce them from both retail discs."""
from collections import Counter
import gzip
from pathlib import Path
from struct import pack, pack_into
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import tracker_gxx_teams as xd
from tracker_gc_battle import LAYOUT, symbols


def validate_asset():
    packed = xd.TARGET.read_bytes()
    assert packed[4:8] == bytes(4)
    raw = gzip.decompress(packed)
    rows = {}
    decks = Counter()
    shadows = set()
    count = 0
    for line in raw.decode("utf8").splitlines():
        fields = line.split("\t")
        assert len(fields) == 7 or (len(fields) == 8 and fields[7] in ("2", "3", "4", "6"))
        battle = int(fields[0])
        assert battle not in rows and int(fields[1]) > 0 and fields[4] and fields[5]
        rows[battle] = fields
        decks[int(fields[7]) if len(fields) == 8 else 1] += 1
        rooms = set(map(int, fields[2].split(","))) if fields[2] else set()
        if fields[3]:
            for area in fields[3].split("|"):
                assert rooms.intersection(dict(xd.ROOMS["GXX"][area]))
        party = fields[6].split("|")
        assert 1 <= len(party) <= 6
        count += len(party)
        for slot in party:
            dex, level, item, shadow, *moves = map(int, slot.split(" "))
            assert 1 <= dex <= 386 and 1 <= level <= 100 and item >= 0
            assert len(moves) == 4 and any(moves)
            if shadow:
                shadows.add(shadow)
                assert all(not m or 356 <= m <= 373 for m in moves)
            else:
                assert all(0 <= m <= 354 for m in moves)

    assert set(rows) == set(range(13, 442)) - {217, 350}
    assert decks == {1: 224, 2: 100, 3: 40, 4: 2, 6: 61}
    assert count == 1509 and shadows == set(range(1, 84)) - {81}  # Togepi is a gift
    assert sum(bool(r[2]) for r in rows.values()) == 356
    assert sum(bool(r[3]) for r in rows.values()) == 172
    assert rows[256][1:] == [
        "49", "10", "Cipher Lab · B2F", "NEXIR", "CIPHER PEON",
        "220 14 0 0 33 316 0 0|353 13 0 0 101 103 282 0|167 14 0 8 356 369 0 0"]
    assert rows[349][1:] == rows[441][1:]  # same trainer for two calls
    assert rows[349][6].split("|")[0] == "335 28 217 30 357 369 0 0"
    assert rows[401][6] == "249 50 0 73 366 372 371 362"
    assert [int(m.split()[3]) for m in rows[402][6].split("|")] == [78, 75, 79, 77, 76, 74]
    assert rows[402][2:6] == rows[425][2:6] == ["74", "Citadark Isle · Dome 2F", "GREEVIL", "GRAND MASTER"]
    assert all(m.split()[3] == "0" for m in rows[425][6].split("|"))
    assert rows[55][2:4] == ["112", "Pyrite Town · Colosseum"]
    assert rows[86][2:4] == ["45", "Realgam Tower · Colosseum"]
    assert rows[115][2:4] == ["", ""]
    assert rows[116][2] == "32" and rows[215][2] == "16"
    assert rows[331][2:4] == ["94", "Phenac City · Prestige Precept Center"]
    assert rows[278][2:4] == ["92", "Cave"]
    assert rows[423][2:4] == ["90,91,92", "Rock|Oasis|Cave"]
    assert rows[288][2:4] == ["119", "ONBS · Roof"]
    for battle in (271, 309, 417):
        assert rows[battle][2:5] == ["119", "", "FINOL"]
    assert rows[218][3] == "" and rows[219][3] == "Gateon Port · Across Bridge"
    assert rows[299][3] == "Phenac City · Stadium (Outside)"
    assert rows[314][2:4] == ["11,100", "Cipher Lab · Outside"]
    assert rows[316][2:4] == ["11,96", "Cipher Lab · Outside|Phenac City · Mayor's House"]
    return raw


def check_virtual(paths):
    packed = xd.VIRTUAL.read_bytes()
    assert packed[4:8] == bytes(4)
    raw = gzip.decompress(packed)
    assert raw == xd.render(paths, virtual=True)
    rows = [line.split("\t") for line in raw.decode("utf8").splitlines()]
    assert len(rows) == 62 and sum(len(r[6].split("|")) for r in rows) == 136
    data = {int(r[0]): r for r in rows}
    assert set(data) == set(range(1001, 1068)) - set(range(1051, 1056))
    assert all(len(r) == 8 and r[2:4] == ["", ""] and r[5] == "SIM TRAINER" and r[7] == "4"
               for r in rows)
    assert data[1001][4:7] == ["POPLET", "SIM TRAINER", "357 50 0 0 19 0 0 0"]
    assert data[1011][6].split("|") == ["292 50 0 0 247 141 0 0"] * 6
    assert data[1032][1] == "72" and data[1033][1] == "66"
    assert data[1032][6].split("|")[0] == "94 60 217 0 325 153 182 212"
    assert data[1067][6] == "25 5 202 0 351 0 0 0|293 5 186 0 304 0 0 0"
    # Resolve the table from the same DOL globals as the live battle reader.
    # The ROM table, not the deck order, determines the opponent indices.
    for path in paths:
        with path.open("rb") as stream:
            code = stream.read(4).decode("ascii", "replace")
            if code not in ("GXXE", "GXXJ"):
                continue
            rel = xd.common_rel(stream)
        base = LAYOUT[code][3]
        addresses = dict(symbols(rel))
        assert xd.word(rel, addresses[base + 0x4C]) == 68
        start = addresses[base + 0x50]
        assert start == 0x3030
        for battle, row in data.items():
            pos = start + 60 * (battle - 1000)
            assert xd.word(rel, pos + 12) == 4 << 16 | int(row[1])
            assert xd.u16(rel, pos + 10) != int(row[1])


def check_calls(path):
    # Keep the numeric argument and invalidate just the consuming instruction.
    # An integer search would still match all four deliberately broken calls.
    with path.open("rb") as stream:
        _, _, files = xd.disc_index(stream)
        for stem, battle, shift, expected in (
            ("D6_dome_2F", 401, 12, 0x092A0010),
            ("D1_labo_B3", 256, 28, 0x09230049),
            ("M2_out", 271, 8, 0x0401FFFF),
            ("M1_gym_1F", 331, 24, 0x06030000),
        ):
            script = bytearray(xd.member(stream, files, stem, 14))
            literal = pack(">II", xd.PUSH, battle)
            offset = script.index(literal) + shift
            assert xd.word(script, offset) == expected
            assert battle in set(xd.calls(script))
            pack_into(">I", script, offset, 0)
            assert literal in script and battle not in set(xd.calls(script))


if __name__ == "__main__":
    data = validate_asset()
    paths = [Path(p) for p in sys.argv[1:]] or list(Path("roms").rglob("*.iso"))
    for path in paths:
        with path.open("rb") as stream:
            if stream.read(4) == b"GXXE":
                check_calls(path)
    assert data == xd.render(paths)
    check_virtual(paths)
    print("GXXE/GXXJ: 427 battles, 1509 slots, 82 shadow IDs, 356 room links, 172 route links, "
          "62 virtual overrides with 136 slots")
