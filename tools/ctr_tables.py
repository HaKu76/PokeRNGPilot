"""Build Gen 6 and 7 base form and move tables from PKHeX and PokeAPI data."""
from pathlib import Path
import csv
import sys

root=Path(sys.argv[1])
out=Path("assets/ironmon")
types="UNKNOWN NORMAL FIGHTING FLYING POISON GROUND ROCK BUG GHOST STEEL FIRE WATER GRASS ELECTRIC PSYCHIC ICE DRAGON DARK FAIRY".split()
for gen, game, size, count, moves, group in [(6,"ao",80,721,621,16),(7,"uu",84,807,728,18)]:
    raw=(root/("personal_"+game)).read_bytes()
    weights=[]
    for dex in range(1,count+1):
        entry=raw[dex*size:(dex+1)*size]
        first=int.from_bytes(entry[28:30],"little")
        if not first:
            continue
        for form in range(1,entry[32]):
            start=(first+form-1)*size
            assert start+size<=len(raw)
            weight=int.from_bytes(raw[start+38:start+40],"little")
            if weight and weight!=int.from_bytes(entry[38:40],"little"):
                weights.append(f"{dex} {form} {weight}")
    (out/f"formweights{gen}.txt").write_bytes(("\n".join(weights)+"\n").encode())
    rows=[]
    for i in range(1,count+1):
        data=raw[i*size:(i+1)*size]
        assert 0<sum(data[:6])<=900 and max(data[6:8])<18
        rows.append(f"{i} {sum(data[:6])} {data[6]} {data[7]} {data[24]} {data[25]}")
    (out/f"species{gen}.txt").write_text("\n".join(rows)+"\n")
    with (root/"moves.csv").open() as f:
        data={int(row["id"]):row for row in csv.DictReader(f)}
    with (root/"move_changelog.csv").open() as f:
        for row in sorted(csv.DictReader(f),key=lambda r:-int(r["changed_in_version_group_id"])):
            if int(row["changed_in_version_group_id"])>group:
                for key in ("type_id","power","pp","accuracy"):
                    if row[key]:
                        data[int(row["move_id"])][key]=row[key]
    classes=bytes(int(data[i]["damage_class_id"])-1 for i in range(1,moves+1))
    (out/f"categories{gen}.bin").write_bytes(classes)
    with (out/f"moves{gen}.txt").open("w") as f:
        for i in range(1,moves+1):
            row=data[i]
            print(types[int(row["type_id"])],row["power"] or 0,row["pp"] or 0,row["accuracy"] or 0,file=f)
