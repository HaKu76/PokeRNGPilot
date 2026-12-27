"""Export factual opponent rosters from local vanilla Japanese cartridges. Requires ndspy."""
import gzip
import shutil
from pathlib import Path
from struct import unpack_from, pack
from ndspy.codeCompression import decompress
from ndspy.fnt import load
from ndspy.narc import NARC

assets = Path("assets/ironmon")
national = [0]+[int(row.split()[0]) for row in (assets/"species.txt").read_text().splitlines()]
# First trainer (ID 1) in each Japanese 32-byte trainer table.
bases = dict(BPE=0x2e385c, BPR=0x1fdff8, BPG=0x1fdfd4, AXV=0x1c4cb4, AXP=0x1c4c44)

# Pointer table indexed by internal species (entry zero duplicates Bulbasaur).
learn_tables = dict(BPE=0x2f9d04, BPR=0x21a1bc, BPG=0x21a19c, AXV=0x1d997c, AXP=0x1d990c)

def learned(data, pos, level, gen5=False):
    slots = []
    while True:
        raw = unpack_from("<H", data, pos)[0]
        if raw == 0xffff:
            break
        if gen5:
            move, required = unpack_from("<HH", data, pos)
            pos += 4
        else:
            move, required = raw & 511, raw >> 9
            pos += 2
        if required > level:
            break
        if move not in slots:
            slots.append(move)
            slots = slots[-4:]
    return slots

def machines(game, data, masks):
    # In Gen V TM93–95 follow the six HMs in both the move and bit tables.
    fifth = game.startswith("IR")
    tm, hm = (50, 8) if game in bases else (92, 6 if fifth else 8)
    count = tm+hm+(3 if fifth else 0)
    start = data.index(pack("<3H", 468, 337, 473) if fifth else pack("<3H", 264, 337, 352))
    moves = unpack_from(f"<{count}H", data, start)
    assert moves[tm:tm+4] == (15,19,57,70)
    assert masks[151] == (1<<count)-1 and masks[132] == 0
    lines = []
    for index, move in enumerate(moves):
        label = f"HM{index-tm+1:02}" if tm <= index < tm+hm else f"TM{index+1-(hm if index>=tm+hm else 0):02}"
        eligible = sorted(dex for dex, mask in masks.items() if mask & (1<<index))
        lines.append(" ".join(map(str,(label,move,*eligible))))
    (assets/f"machines{game}.gz").write_bytes(gzip.compress(("\n".join(lines)+"\n").encode(),mtime=0))

# Japanese trainer class names use 11 bytes each, names use 6.
class_tables = dict(BPE=0x2e3564, BPR=0x1fdb3c, BPG=0x1fdb18, AXV=0x1c4a14, AXP=0x1c49a4)

def identities(data, game, ids):
    alphabet = {int(row[1:5],16):row[6:-1] for key in "LJ"
                for row in (assets/"nicknames.txt").read_text(encoding="utf8").splitlines() if row.startswith(key)}
    def text(pos, size):
        raw = data[pos:pos+size].split(b"\xff")[0]
        return "".join(alphabet[b] for b in raw).strip()
    rows = []
    for tid in ids:
        start = bases[game]+32*(tid-1)
        flags, profession, music, pic = data[start:start+4]
        name = text(start+4,6)
        role = text(class_tables[game]+11*profession,11)
        assert flags <= 3 and role and not any(c in role+name for c in "|\t\n"), (game, tid)
        rows.append(f"{tid}\t{flags}\t{pic}\t{254 if music & 128 else 0}\t{role}\t{name}\n")
    (assets/f"identities{game}.gz").write_bytes(gzip.compress("".join(rows).encode(),mtime=0))

def gba_teams(f, game, ids):
    data = f.read()
    start = data.index(bytes.fromhex("000000000000000020073584081ee40020073584081ee400"))
    machines(game, data, {dex: unpack_from("<Q",data,start+8*i)[0] for i,dex in enumerate(national) if dex})
    identities(data, game, ids)
    profiles = []
    for tid in ids:
        start = bases[game]+32*(tid-1)
        flags, count = data[start], data[start+24]
        pos = unpack_from("<I", data, start+28)[0]-0x8000000
        assert flags <= 3 and 1 <= count <= 6 and 0 < pos < len(data), (game, tid)
        items = unpack_from("<4H", data, start+10)
        double = data[start+18]
        ai = unpack_from("<I", data, start+20)[0]
        assert double in (0,1) and max(items)<377, (game,tid,items,double)
        total = 0
        for i in range(count):
            iv, level, mon = unpack_from("<3H", data, pos)
            assert iv <= 255
            total += iv*31//255
            item = unpack_from("<H", data, pos+6)[0] if flags & 2 else 0
            moves = unpack_from("<4H", data, pos+6+(flags & 2)) if flags & 1 else ()
            if not flags & 1:
                pointer = unpack_from("<I", data, learn_tables[game]+4*mon)[0]
                assert 0x8000000 <= pointer < 0x8000000+len(data)
                moves = learned(data, pointer-0x8000000, level)
            yield tid, national[mon], level, item, iv*31//255, *filter(bool, moves)
            pos += 16 if flags & 1 else 8

        profiles.append(" ".join(map(str,(tid, double, ai, total//count, *filter(bool,items)))))
    (assets/f"profiles{game}.gz").write_bytes(gzip.compress(("\n".join(profiles)+"\n").encode(),mtime=0))

def ds_archive(f):
    header = f.read(80)
    off, size, fat = unpack_from("<III", header, 64)
    f.seek(off)
    tree = load(f.read(size))
    def archive(name):
        number = tree.idOf(name)
        if number is None:
            raise FileNotFoundError(name)
        f.seek(fat+8*number)
        a, b = unpack_from("<II", f.read(8))
        f.seek(a)
        return NARC(f.read(b-a)).files
    return header, archive

def ds_rosters(archive, game, ids, learn, other=None, variants=None):
    if game.startswith("IR"):
        n = 2 if game in ("IRA","IRB") else 1
        meta, teams = (archive("a/0/9/"+str(i)) for i in (n,n+1))
    elif game.startswith("IP"):
        meta, teams = archive("a/0/5/5"), archive("a/0/5/6")
    else:
        meta, teams = archive("poketool/trainer/trdata.narc"), archive("poketool/trainer/trpoke.narc")
    if other is not None:
        assert len(meta)==len(teams)
        primary=set(ids)
        ids=range(1,len(meta))
    for tid in ids:
        flags, count = meta[tid][0], meta[tid][3]
        assert flags <= 3 and 1 <= count <= 6, (game, tid, flags, count)
        data = teams[tid]
        pos = 0
        for i in range(count):
            difficulty = data[pos]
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
            assert 1 <= mon <= (649 if game.startswith("IR") else 493) and 1 <= level <= 100
            if not flags & 1:
                index=(variants or {}).get(mon*32+form,mon)
                moves = learned(learn[index], 0, level, game.startswith("IR"))
            row=(tid, mon, level, item, difficulty*31//255, *filter(bool, moves))
            if other is not None and tid not in primary:
                assert all(1<=move<=(559 if game.startswith("IR") else 467) for move in row[5:])
                other.append((form,*row))
            else:
                assert form == 0, (game, tid, mon, form)
                yield row
        assert 0 <= len(data)-pos < 4, (game, tid, len(data), pos)

def ds_learn(archive, game):
    if game.startswith("IR"):
        return archive("a/0/1/8")
    elif game.startswith("IP"):
        return archive("a/0/3/3")
    else:
        return archive("poketool/personal/wotbl.narc")

def ds_teams(f, game, ids):
    header, archive = ds_archive(f)
    fifth = game.startswith("IR")
    path = "a/0/1/6" if fifth else "a/0/0/2" if game.startswith("IP") else {
        "APA":"poketool/personal_pearl/personal.narc",
        "ADA":"poketool/personal/personal.narc",
        "CPU":"poketool/personal/pl_personal.narc"}[game]
    personal = archive(path)
    arm, _, _, length = unpack_from("<4I",header,32)
    f.seek(arm)
    offset = 40 if fifth else 28
    def compatibility(index):
        return int.from_bytes(personal[index][offset:offset+13],"little")
    masks = {dex:compatibility(dex) for dex in range(1,650 if fifth else 494)}
    profile = {"CPU":"pt","ADA":"d","APA":"d","IPK":"hgss","IPG":"hgss",
               "IRB":"bw","IRA":"bw","IRE":"b2w2","IRD":"b2w2"}[game]
    fixed = {386:496,413:499,487:501,492:502,479:503}
    variants = {}
    for line in (assets/"forms/nds.txt").read_text(encoding="utf8").splitlines():
        fields = line.split()
        if fields[0] != profile:
            continue
        dex, form = int(fields[4]), int(fields[1])
        start = unpack_from("<H",personal[dex],28)[0] if fifth else fixed[dex]
        index = start+form-1
        variants[dex*32+form] = index
        ability = 24 if fifth else 22
        a,b = personal[index][ability:ability+2]
        assert [a,b or a] == list(map(int,fields[8:10])), (game,dex,form,a,b)
        mask = compatibility(index)
        if mask != masks[dex]:
            masks[dex*32+form] = mask
    machines(game, decompress(f.read(length)), masks)
    learn = ds_learn(archive, game)
    records = []
    for key,index in variants.items():
        moves = []
        data = learn[index]
        for pos in range(0,len(data),4 if fifth else 2):
            raw = unpack_from("<H",data,pos)[0]
            if raw == 0xffff:
                break
            move, level = unpack_from("<HH",data,pos) if fifth else (raw&511,raw>>9)
            assert 1 <= level <= 100 and 1 <= move <= (559 if fifth else 467), (game,key,level,move)
            moves.append(f"{level}:{move}")
        hidden = personal[index][26] if fifth else 0
        records.append(f"{key} {hidden} "+",".join(moves))
    (assets/f"variants{game}.txt").write_text("\n".join(records)+"\n",encoding="ascii",newline="\n")
    other=[]
    yield from ds_rosters(archive, game, ids, learn, other, variants)
    text="".join(" ".join(map(str,row))+"\n" for row in other)
    (assets/f"rosters{game}.gz").write_bytes(gzip.compress(text.encode(),mtime=0))

def export(f, game):
    source = dict(APA="ADA", IPG="IPK", IRD="IRE").get(game, game)
    with gzip.open(assets/f"routes{source}.gz", "rt", encoding="utf8") as routes:
        rows = [line.rstrip("\n").split("\t") for line in routes]
    if game not in bases:
        folder = ("BW" if game in ("IRB", "IRA") else "BW2") if game.startswith("IR") else ("HGSS" if game.startswith("IP") else "DPPT")
        portraits = Path("work/ndstracker/ironmon_tracker/images/trainers") / folder
        images = {file.stem[:-3].casefold(): file for file in portraits.glob("*_vs.png")}
        for name in {r[3] for r in rows if r[0] == "D" and r[3]}:
            shutil.copyfile(images[name.casefold()], assets/f"vs_{folder}_{name}.png")
    ids = sorted({int(r[2]) for r in rows if r[0]=="D" or (r[0]=="T" and r[7]=="1")})
    stream = gba_teams if game in bases else ds_teams
    team = list(stream(f, game, ids))
    for tid, dex, level, item, iv, *moves in team:
        assert 0 <= iv <= 31
        assert 1 <= dex <= (386 if game in bases else 649 if game.startswith("IR") else 493) and 1 <= level <= 100 and item < 640 and 1 <= len(moves) <= 4 and all(0 < m <= (354 if game in bases else 559 if game.startswith("IR") else 467) for m in moves), (game,tid,dex,level,item,iv,moves)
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
