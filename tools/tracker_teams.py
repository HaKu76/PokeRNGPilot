"""Export factual opponent rosters from local vanilla Japanese cartridges. Requires ndspy."""
import gzip
from pathlib import Path
from struct import unpack_from
from ndspy.fnt import load
from ndspy.narc import NARC

assets = Path("assets/ironmon")
national = [0]+[int(row.split()[0]) for row in (assets/"species.txt").read_text().splitlines()]
# First trainer (ID 1) in each Japanese 32-byte trainer table.
bases = dict(BPE=0x2e385c, BPR=0x1fdff8, BPG=0x1fdfd4, AXV=0x1c4cb4, AXP=0x1c4c44)

def gba_teams(f, game, ids):
    data = f.read()
    for tid in ids:
        start = bases[game]+32*(tid-1)
        flags, count = data[start], data[start+24]
        pos = unpack_from("<I", data, start+28)[0]-0x8000000
        assert flags <= 3 and 1 <= count <= 6 and 0 < pos < len(data), (game, tid)
        for i in range(count):
            _, level, mon = unpack_from("<3H", data, pos)
            item = unpack_from("<H", data, pos+6)[0] if flags & 2 else 0
            moves = unpack_from("<4H", data, pos+6+(flags & 2)) if flags & 1 else ()
            yield tid, national[mon], level, item, 0, *filter(bool, moves)
            pos += 16 if flags & 1 else 8

def ds_teams(f, game, ids):
    off, size, fat = unpack_from("<III", f.read(80), 64)
    f.seek(off)
    tree = load(f.read(size))
    def archive(name):
        f.seek(fat+8*tree.idOf(name))
        a, b = unpack_from("<II", f.read(8))
        f.seek(a)
        return NARC(f.read(b-a)).files
    if game.startswith("IR"):
        n = 2 if game in ("IRA","IRB") else 1
        meta, teams = (archive("a/0/9/"+str(i)) for i in (n,n+1))
    elif game.startswith("IP"):
        meta, teams = archive("a/0/5/5"), archive("a/0/5/6")
    else:
        meta, teams = archive("poketool/trainer/trdata.narc"), archive("poketool/trainer/trpoke.narc")
    for tid in ids:
        flags, count = meta[tid][0], meta[tid][3]
        assert flags <= 3 and 1 <= count <= 6, (game, tid, flags, count)
        data = teams[tid]
        pos = 0
        for i in range(count):
            level, mon = unpack_from("<HH", data, pos+2)
            pos += 6
            if game.startswith("IR"):
                form = unpack_from("<H", data, pos)[0]
                pos += 2
            else:
                form, mon = mon >> 10, mon & 1023
            item = unpack_from("<H", data, pos)[0] if flags & 2 else 0
            pos += flags & 2
            moves = unpack_from("<4H", data, pos) if flags & 1 else ()
            pos += 8 if flags & 1 else 0
            if game.startswith("IP") or game == "CPU":
                pos += 2
            yield tid, mon, level, item, form, *filter(bool, moves)
        assert 0 <= len(data)-pos < 4, (game, tid, len(data), pos)

def export(f, game):
    source = dict(APA="ADA", IPG="IPK", IRD="IRE").get(game, game)
    with gzip.open(assets/f"routes{source}.gz", "rt", encoding="utf8") as routes:
        rows = [line.rstrip("\n").split("\t") for line in routes]
    ids = sorted({int(r[2]) for r in rows if r[0]=="D" or (r[0]=="T" and r[7]=="1")})
    stream = gba_teams if game in bases else ds_teams
    team = list(stream(f, game, ids))
    for tid, dex, level, item, form, *moves in team:
        assert 1 <= dex <= (386 if game in bases else 649 if game.startswith("IR") else 493) and 1 <= level <= 100 and item < 640 and all(m<=559 for m in moves), (game,tid,dex,level,item,form,moves)
    text = "".join(" ".join(map(str,row))+"\n" for row in team)
    (assets/f"teams{game}.gz").write_bytes(gzip.compress(text.encode(),mtime=0))
    print(game, len(ids), len(team))

if __name__ == "__main__":
    for path in sorted(Path("roms").glob("*")):
        if path.suffix.lower() not in (".gba",".nds"):
            continue
        with path.open("rb") as f:
            f.seek(172 if path.suffix.lower()==".gba" else 12)
            code = f.read(4).decode("ascii","ignore")
            if code.endswith("J") and code[:3] in (*bases,"ADA","APA","CPU","IPK","IPG","IRA","IRB","IRE","IRD"):
                f.seek(0)
                export(f,code[:3])
