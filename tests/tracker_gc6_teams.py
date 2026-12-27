"""Verify Colosseum battle references. Supply local GC6E/GC6J ISOs to re-extract."""
import gzip
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from tracker_gc6_teams import ASSETS, crosscheck
from tracker_gc_rooms import ROOMS


def verify(payload):
    rows, teams, shadows = {}, {}, {}
    rooms_seen = set()
    labels = set()
    wild = {}
    with gzip.open(ASSETS / "wildGC6.gz", "rt", encoding="utf8") as source:
        for line in source:
            row = line.rstrip("\n").split("\t")
            if row[0] == "A":
                area = row[1]
                wild[area] = set()
            elif row[2].startswith("Snag"):
                wild[area].add((int(row[3]), int(row[4])))

    for line in payload.decode("utf8").splitlines():
        battle, trainer, rooms, area, name, role, team = line.split("\t")
        key = int(battle)
        assert 0 < key < 566 and key not in rows and 0 <= int(trainer) < 820
        assert role and name.isascii() and bool(name) == (key != 474)
        rows[key] = (int(trainer), rooms, area, name, role)
        room_ids = set(map(int, rooms.split(",")))
        assert all(0 < room < 200 for room in room_ids)
        rooms_seen.update(room_ids)
        if area:
            assert room_ids.intersection(dict(ROOMS["GC6"][area]))
            labels.add(area)
        teams[key] = [tuple(map(int, mon.split())) for mon in team.split("|")]
        assert 1 <= len(teams[key]) <= 6
        for species, level, item, shadow, a, b, c, d in teams[key]:
            assert 1 <= species <= 386 and 1 <= level <= 100 and 0 <= item < 377
            assert a > 0 and 0 <= min(b, c, d) <= max(a, b, c, d) <= 354
            if shadow:
                assert (species, level) in wild[area]
                assert shadows.setdefault(shadow, (species, level)) == (species, level)

    assert len(rows) == len({r[0] for r in rows.values()}) == 467
    assert sum(map(len, teams.values())) == 1523
    assert len(rooms_seen) == 61 and len(shadows) == 48
    assert set(wild) - labels == {"Pyrite Town · Duking's House", "Phenac City · Card E Room"}
    assert rows[10] == (10, "1", "Outskirt Stand · Outside", "WILLIE", "RIDER")
    assert teams[10] == [(263, 24, 0, 0, 33, 45, 0, 0), (263, 24, 0, 0, 33, 39, 0, 0)]
    assert rows[132] == (130, "15", "Pyrite Cave · Outside", "DOKEN", "HUNTER")
    assert teams[132][0] == (211, 33, 211, 15, 42, 107, 40, 57)
    assert rows[134][2:] == rows[132][2:] and teams[134][0][3] == 0
    assert [rows[b][2] for b in (53, 59, 95)] == ["", "Pyrite Town · Duel Square", "Pyrite Town · Entrance"]
    assert [rows[b][2] for b in (27, 30, 33)] == [f"Phenac City · {side} Exit" for side in ("West", "East", "South")]
    # Both variants are referenced directly by the tower's script. Only
    # the first of each pair has the missed starter from Phenac City.
    for key, species in ((28, 153), (31, 156), (34, 159)):
        assert rows[key][1:3] == rows[key+1][1:3] == ("115", "Realgam Tower")
        assert rows[key-1][3] == rows[key][3] == rows[key+1][3]
        assert teams[key][0][:2] == (species, 30) and teams[key-1][0][3] == teams[key][0][3]
        assert not any(mon[3] for mon in teams[key+1])
    assert rows[383][2] == "Shadow Pokémon Lab · B1F" and rows[391][2] == "Shadow Pokémon Lab · B2F"
    assert rows[211][1] == "76" and rows[220][2] == "" and rows[229][2] == "Mt. Battle · 10F"
    assert rows[319][1:4] == ("95", "Mt. Battle · 100F", "SOMEK")
    assert rows[441][1:4] == ("118", "Realgam Tower · Colosseum", "EVICE")
    assert teams[441][0] == (248, 55, 110, 44, 242, 87, 157, 59)
    assert teams[442][0][0] == 306 and teams[442][0][3] == 0
    assert rows[380][1:] == rows[565][1:] == ("64,125", "The Under · Deep Colosseum", "AGNOL", "DEEP KING")
    assert teams[380][1:] == teams[565] and teams[380][0][3] == 57
    assert rows[474][3:] == ("", "SHADY GUY")
    # NPC cutscene, dummy tournament entries, and dynamic card battles.
    assert not {189, 190, 191, 192, 361, 362, 363, 364, 521, 525, 561}.intersection(rows)
    print(len(rows), "battles,", sum(map(len, teams.values())), "party slots,",
          len(rooms_seen), "rooms,", len(labels), "route labels,", len(shadows), "shadows")


if __name__ == "__main__":
    archive = (ASSETS / "trainersGC6.gz").read_bytes()
    assert archive[4:8] == bytes(4)
    payload = gzip.decompress(archive)
    verify(payload)
    paths = [Path(path) for path in sys.argv[1:]] or list((ROOT / "roms").rglob("*.iso"))
    if paths:
        assert crosscheck(paths) == payload
        print("GC6E and GC6J room scripts, battle IDs and parties verified")
