"""Extract move parameters, contact and signed priority from original NDS cartridges."""
from pathlib import Path
from struct import unpack_from
import sys

from ndspy.fnt import load
from ndspy.narc import NARC


def read_moves(f, header, game):
    off, size, fat = unpack_from("<III", header, 64)
    f.seek(off)
    tree = load(f.read(size))
    fifth = game.startswith("IR")
    name = ("a/0/2/1" if fifth else "a/0/1/1" if game.startswith("IP") else
            "poketool/waza/pl_waza_tbl.narc" if game == "CPU" else "poketool/waza/waza_tbl.narc")
    f.seek(fat + 8 * tree.idOf(name))
    a, b = unpack_from("<II", f.read(8))
    f.seek(a)
    records = NARC(f.read(b-a)).files
    limit, stride, flags, priority = (559, 36, 32, 6) if fifth else (467, 16, 11, 10)
    assert len(records) > limit
    rows = []
    for record in records[1:limit+1]:
        assert len(record) == stride
        value = unpack_from("b", record, priority)[0]
        assert -7 <= value <= 5
        power = record[3]
        accuracy = record[4 if fifth else 5]
        pp = record[5 if fifth else 6]
        # The game encodes variable power as 1 and bypassed accuracy as 101.
        if len(rows)==94:
            assert accuracy == (70 if game in ("ADA", "APA") else 60)
            accuracy = 60  # Diamond/Pearl override on panel load.
        rows.append((record[flags] & 1, value, 0 if power==1 else power, pp, 0 if accuracy==101 else accuracy))
    assert rows[67][:2] == (1, -5) and rows[97][:2] == (1, 1) and rows[84][:2] == (0, 0)
    assert rows[181][:2] == (0, 4 if fifth else 3)
    assert rows[244][:2] == (1, 2 if fifth else 1)
    return rows


games = "ADA APA CPU IPK IPG IRA IRB IRE IRD".split()
tables = {}
count = 0
for path in Path(sys.argv[1] if len(sys.argv)>1 else "roms").rglob("*.nds"):
    with path.open("rb") as f:
        header = f.read(80)
        game = header[12:15].decode("ascii", errors="replace")
        if game not in games:
            continue
        rows = read_moves(f, header, game)
        assert tables.setdefault(game, rows) == rows, path
        count += 1
assert set(tables) == set(games)
print(count, "cartridges")

for gen, group in [(4,games[:5]), (5,games[5:])]:
    rows = tables[group[0]]
    assert all(tables[game] == rows for game in group)
    path = Path(f"assets/ironmon/moves{gen}.txt")
    source = path.read_text().splitlines()
    assert len(source)==len(rows)
    path.write_text("".join(f"{line.split()[0]} {power} {pp} {acc}\n" for line,(_,_,power,pp,acc) in zip(source,rows)),newline="\n")
    print(gen, len(rows), sum(c for c,p,*_ in rows), sum(p!=0 for c,p,*_ in rows))
    Path(f"assets/ironmon/moveflags{gen}.bin").write_bytes(bytes((p+8)*2+c for c,p,*_ in rows))
