"""Build Gen 6 and 7 base form and move tables from PKHeX and PokeAPI data."""
from pathlib import Path
import csv
import argparse

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument("root",type=Path)
parser.add_argument("csv_path",nargs="?",type=Path)
parser.add_argument("--moves-only",action="store_true")
args=parser.parse_args()
root=args.root
out=Path("assets/ironmon")
types="UNKNOWN NORMAL FIGHTING FLYING POISON GROUND ROCK BUG GHOST STEEL FIRE WATER GRASS ELECTRIC PSYCHIC ICE DRAGON DARK FAIRY".split()
def export_moves(root,gen,moves,group):
    with (root/"moves.csv").open() as f:
        data={int(row["id"]):row for row in csv.DictReader(f)}
    with (root/"move_changelog.csv").open() as f:
        for row in sorted(csv.DictReader(f),key=lambda r:-int(r["changed_in_version_group_id"])):
            if int(row["changed_in_version_group_id"])>group:
                for key in ("type_id","power","pp","accuracy","priority"):
                    if row[key]:
                        data[int(row["move_id"])][key]=row[key]
    # Gen VI differences not represented by the CSV changelog.
    if gen==6:
        data[502]["priority"]="1"
        data[594]["damage_class_id"]="2"
    with (root/"move_flag_map.csv").open() as f:
        contact={int(r["move_id"]) for r in csv.DictReader(f) if r["move_flag_id"]=="1"}
    assert 1 in contact and 98 in contact and 85 not in contact and 713 in contact
    flags=bytearray()
    for i in range(1,moves+1):
        priority=int(data[i]["priority"])
        assert -7<=priority<=5
        flags.append((priority+8)*2+int(i in contact))
    (out/f"moveflags{gen}.bin").write_bytes(flags)
    classes=bytes(int(data[i]["damage_class_id"])-1 for i in range(1,moves+1))
    (out/f"categories{gen}.bin").write_bytes(classes)
    with (out/f"moves{gen}.txt").open("w",newline="\n") as f:
        for i in range(1,moves+1):
            row=data[i]
            print(types[int(row["type_id"])],row["power"] or 0,row["pp"] or 0,row["accuracy"] or 0,file=f)

for gen, game, size, count, moves, group in [(6,"ao",80,721,621,16),(7,"uu",84,807,728,18)]:
    export_moves(args.csv_path or root,gen,moves,group)
    if args.moves_only:
        continue
    raw=(root/("personal_"+game)).read_bytes()
    # Reuse only the artwork/name mapping. Derive all stat and type
    # values from the CTR personal records, including form-specific abilities.
    forms=[]
    variants={}
    with ((args.csv_path or root)/"pokemon.csv").open() as f:
        source={int(r["id"]):r for r in csv.DictReader(f)}
    labels=(out/"forms/nds.txt").read_text(encoding="utf8").splitlines()
    if gen==7:
        # PokeAPI sprites d7b009d9, versions/generation-vii/icons/{pokemon_id}.png
        with ((args.csv_path or root)/"pokemon.csv").open() as f:
            alola=[r["species_id"] for r in csv.DictReader(f) if r["identifier"].endswith("-alola") and "totem" not in r["identifier"]]
        assert len(set(alola))==18
        labels.extend(f"alola 1 Alolan alola {dex}" for dex in alola)
    # XY has records for Mega Latias and Latios, but their stones
    # are unavailable there. Only expose usable forms per title.
    introduced={}
    # Source IDs explicitly select battle-relevant alternate forms. Exclude
    # unreleased Eternal Flower Floette and forms added after USUM.
    extra=set(range(10025,10033))|{10086,10181,10151,10152,10155,10156,10157}|set(range(10116,10121))|set(range(10123,10128))|set(range(10136,10143))
    source_ids={}
    with ((args.csv_path or root)/"pokemon_forms.csv").open() as f:
        for r in csv.DictReader(f):
            slug=r["form_identifier"]
            pid=int(r["pokemon_id"])
            if pid not in extra and slug not in ("mega","mega-x","mega-y","primal"):continue
            version=int(r["introduced_in_version_group_id"])
            if version>group:continue
            dex=int(source[pid]["species_id"])
            introduced[pid]=16 if dex in (380,381) else version
            source_ids[dex,slug]=pid
            title=slug.title()
            if dex==718 and slug[0].isdigit():title=title.replace("10","10%").replace("50","50%")
            labels.append(f"battle {int(r['form_order'])-1} {title} {slug} {dex}")
    assert len(introduced)==(82 if gen==7 else 59)
    for line in labels:
        label=line.split()
        if label[0] not in ("b2w2","alola","battle"):continue
        dex,form=int(label[4]),int(label[1])
        entry=raw[dex*size:(dex+1)*size]
        first=int.from_bytes(entry[28:30],"little")
        assert first and 0<form<entry[32]
        offset=(first+form-1)*size
        data=raw[offset:offset+size]
        assert len(data)==size and max(data[6:8])<18 and 0<sum(data[:6])<=900
        assert (out/f"forms/{dex}-{label[3]}.png").is_file()
        fields=[gen,*label[1:5],sum(data[:6]),*data[6:8],*data[24:26],*data[:3],*data[4:6],data[3]]
        slug="resolute" if label[3]=="resolution" else label[3]
        if (dex,slug) in source_ids:pid=source_ids[dex,slug]
        else:pid,=[i for i,r in source.items() if int(r["species_id"])==dex and r["identifier"].endswith("-"+slug)
              and 10000<i<=10115 and "totem" not in r["identifier"]]
        if pid in introduced:
            fields.append(introduced[pid])
        forms.append(" ".join(map(str,fields)))
        variants[pid]=(dex*32+form+(32768 if dex<32 else 0),data[26])
    assert len(forms)==len(variants)==(124 if gen==7 else 83)
    (out/f"forms/ctr{gen}.txt").write_bytes(("\n".join(forms)+"\n").encode())
    levels={}
    with ((args.csv_path or root)/"pokemon_moves.csv").open() as f:
        for row in csv.DictReader(f):
            species=int(row["pokemon_id"])
            if species not in variants or row["pokemon_move_method_id"]!="1":continue
            version=int(row["version_group_id"])
            if version not in (group-1,group):continue
            move=int(row["move_id"])
            assert 1<=move<=moves
            levels.setdefault((version,species),[]).append((int(row["level"]),int(row["order"] or 0),move))
    for version in (group-1,group):
        rows=[]
        for species,(key,hidden) in variants.items():
            if version<introduced.get(species,0):continue
            learn=",".join(f"{lv}:{move}" for lv,_,move in sorted(levels[version,species]))
            rows.append(f"{key} {hidden} {learn}")
        (out/f"variants{version}.txt").write_bytes(("\n".join(rows)+"\n").encode())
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
