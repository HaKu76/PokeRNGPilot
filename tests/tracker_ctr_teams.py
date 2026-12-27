"""Offline comparison with the eight original trainer archives and Citra's boss list."""
from pathlib import Path
from struct import unpack_from
import ast
import gzip
import re
import sys
import tarfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from tracker_ctr_rom import files, games, read
from tracker_ctr_teams import ASSETS, export

# (files in RomFS, trainer count, member count, field assignments, distinct zones).
DATA = [
    ("EKJ EK2", "a/0/3/8", "a/0/4/0", 784, 1572, 231, 50),
    ("ECR ECL", "a/0/3/6", "a/0/3/8", 949, 1868, 389, 87),
    ("BND BNE", "a/1/0/5", "a/1/0/6", 484, 853, 180, 54),
    ("A2A A2B", "a/1/0/6", "a/1/0/7", 652, 1139, 239, 75),
]
ANCHORS = [
    {1: 270, 3: 286, 27: 306, 603: 262},
    {7: 24, 9: 82, 944: 516, 949: 171},
    # Two near-identical routes and a separate water section share area 0.
    # Zone 0 is a valid destination. Another Melemele Sea zone is in area 2.
    {1: 0, 25: 1, 34: 6, 37: 5, 472: 3},
    {1: 0, 25: 3, 34: 10, 37: 9, 643: 373},
]


def boss_names():
    # Load the static lists without executing the tracker or reading any logs.
    with tarfile.open(ROOT / "work/citra-src.tgz") as archive:
        text = archive.extractfile("Citra-Tracker-v2-main/util/logreader.py").read().decode()
    text = text[text.index("def trainerlist("):]
    blocks = re.findall(r"^        name = (\[.*?\])\s+idx = (\[.*?\])", text, re.M)
    assert len(blocks) == 4
    for game, (names, indices) in enumerate(blocks):
        names, indices = ast.literal_eval(names), ast.literal_eval(indices)
        if game == 1:
            names.insert(13, names.pop(0))
        result = {}
        for n, name in zip(indices, names, strict=True):
            result[n+1] = re.sub(r" (?:#|v)\d+$", "", name.removeprefix("E4 ")).removesuffix(" (Champ)")
        yield result


def records(data, count):
    # Read the flat FATB table sequentially, independently of the generator's
    # FATO indirection and variable-sized folder reader.
    base = unpack_from("<I", data, 16)[0]
    pos = base - 12 - count * 16
    assert data[pos-12:pos-8] == b"BTAF"
    assert unpack_from("<I", data, pos-4)[0] == count
    for i in range(count):
        mask, start, end, size = unpack_from("<4I", data, pos + i*16)
        assert mask == 1 and start + size <= end
        yield data[base+start:base+start+size]


def verify(code, game, path, names, update):
    _, meta, teams, count, total, linked, areas = DATA[game]
    if update:
        with update.open("rb") as stream:
            # An update replacing one of these would need separate verification.
            archive = files(stream)
            assert not {meta, teams} & archive.keys()
            if game == 0:
                # X and Y replace the field archive, but keep trainer
                # placements and encounter tables from the base games.
                from tracker_ctr_location6 import zones
                with path.open("rb") as original:
                    assert list(zones(code, original, files(original))) == list(zones(code, stream, archive))
            elif game == 1:
                assert "a/0/1/3" not in archive
            else:
                assert not {"a/0/7/7", "a/0/9/1", "a/0/8/2", "a/0/8/3"} & archive.keys()
    with path.open("rb") as stream:
        idx = files(stream)
        source = list(records(read(stream, idx, meta), count+1))
        party = list(records(read(stream, idx, teams), count+1))
    rows = gzip.decompress((ASSETS / f"trainers{code}.gz").read_bytes())
    assert rows == export(code, path)
    assert len(rows.splitlines()) == count
    member_count = 0
    locations = {}
    species = {}
    for trainer, line in enumerate(rows.decode().splitlines(), 1):
        key, role, zone, title, name, category, members = line.split("\t")
        assert int(key) == trainer and not title
        if zone:
            locations[trainer] = int(zone)
        assert name == names.get(trainer, "") and bool(category) == bool(name)
        header, raw = source[trainer], party[trainer]
        size = header[7 if game == 1 else 3]
        width, rem = divmod(len(raw), size)
        assert not rem and width in ((8, 10, 16, 18) if game < 2 else (32,))
        assert int(role) == (int.from_bytes(header[2:4], "little") if game == 1 else header[1 if game == 0 else 0])
        team = [tuple(map(int, entry.split())) for entry in members.split("|")]
        assert len(team) == size
        member_count += size
        species[trainer] = tuple(row[0] for row in team)
        for i, row in enumerate(team):
            dex, level, item, form, *moves = row
            assert 0 < dex <= (721, 721, 802, 807)[game] and 1 <= level <= 100
            assert len(moves) == 4 and max(moves) <= (617, 621, 719, 728)[game]
            words = unpack_from(f"<{width//2}H", raw, width*i)
            if game < 2:
                assert words[1:4] == (level, dex, form)
                assert item == (words[4] if width in (10, 18) else 0)
                assert tuple(moves) == (words[-4:] if width >= 16 else (0,)*4)
            else:
                assert words[7:11] == (level, dex, form, item)
                assert words[12:] == tuple(moves)
    assert member_count == total
    assert len(locations) == linked and len(set(locations.values())) == areas
    assert ANCHORS[game].items() <= locations.items()
    if game == 0:
        assert species[6] == (283, 666) and species[734] != species[6] and 734 not in names
    elif game == 1:
        assert species[561] == (74, 299) and names[561] == "Roxanne"
        assert species[583][-1] == 475 and names[583] == "Wally"
    else:
        assert species[23] == ((56, 296, 739) if game == 2 else (66, 296, 739))
    print(f"{code}: {count} teams, {total} members, {linked} field trainers in {areas} zones")


if __name__ == "__main__":
    paths, updates = games(), games(updates=True)
    for game, names in enumerate(boss_names()):
        for code in DATA[game][0].split():
            verify(code, game, paths[code], names, updates.get(code))
