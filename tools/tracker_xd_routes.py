"""Build GameCube route pages from PokéAPI and PokéFinder Gen3 data."""
from collections import defaultdict
import csv
import json
import gzip
from pathlib import Path
import struct
import sys

from tracker_gc_rooms import ROOMS, room_ids

data = Path(sys.argv[1] if len(sys.argv)>1 else "work/g3/xd.bin").read_bytes()
assert len(data)==42
lines=[]
for i, (en,zh) in enumerate(zip(("Rock","Oasis","Cave"),("岩石","绿洲","洞窟"))):
    assert data[14*i]==i
    lines.append(f"A\t{en}\t{zh}\t")
    # PokeSpotGenerator.cpp encounterTable thresholds 50, 85, 100
    for j,rate in enumerate((50,35,15)):
        dex,hi,lo=struct.unpack_from("<HBB",data,14*i+2+4*j)
        assert 1<=dex<=386 and 1<=lo<=hi<=100
        lines.append(f"W\t\tPokeSpot\t{dex}\t{lo}\t{hi}\t{rate}")


root = Path("work/pokeapi-data/data/v2/csv")
def read(name):
    with (root / (name + ".csv")).open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.reader(stream)
        next(rows)
        yield from rows

def names(table):
    return {k:text for k,lang,text,*_ in read(table) if lang=="9" and text}

locations = names("location_names")
sections = names("location_area_prose")
areas = {k:(locations.get(loc,loc),sections.get(k,tag.replace("-"," "))) for k,loc,_,tag in read("location_areas")}
methods = {k:tag.replace("-", " ").title() for k,tag,_ in read("encounter_methods")}
slots = {k:methods[m] for k,_,m,*_ in read("encounter_slots")}
species = {k:int(n) for k,_,n,*_ in read("pokemon")}
pf = json.loads(Path("work/pf-latest/Core/Resources/EncounterTables/Gen3/encounters.json").read_text())
for version,code,game in (("19","GC6","Colosseum"),("20","GXX","Gales")):
    templates = {e["specie"]:e for key in ("galesColo","galesColoShadow") for e in pf[key] if e["version"]=="Game::"+game}
    routes = defaultdict(list)
    if version=="20":
        for line in lines:
            if line.startswith("A"):
                area=line.split("\t")[1]
            else:
                routes[area].append(line)
    for eid,v,area,slot,mon,lo,hi in read("encounters"):
        if v!=version or slots[slot]=="Pokespot":
            continue
        location,section=areas[area]
        if section.startswith(location+" "):
            section=section[len(location):].strip()
            if section.startswith("(") and section.endswith(")"):
                section=section[1:-1]
        if section.endswith(" Pokespot"):
            location=section.split()[0]
            assert location in routes
        elif section and section!=location:
            location+=" · "+section
        dex=species[mon]
        assert 1<=dex<=386 and lo==hi
        entry=templates.get(dex)
        if entry:
            # Use the same levels as the RNG calculator, including Shroomish and Kangaskhan.
            lo=hi=str(entry["level"])
        lock="never" if entry and entry.get("shiny")=="Shiny::Never" else ""
        routes[location].append(f"W\t{lock}\t{slots[slot]}\t{dex}\t{lo}\t{hi}\t")
    if code == "GC6":
        # D4_tower_1F_2 can start battles 28, 31 or 34 with the shadow
        # starter. Entries 29, 32 and 35 instead have no shadow. As for
        # other conditional rematches, do not assign an encounter rate.
        for dex in (153, 156, 159):
            row = f"W\t\tSnag Rematch\t{dex}\t30\t30\t"
            if row not in routes["Realgam Tower"]:
                routes["Realgam Tower"].append(row)
    assert ROOMS[code].keys() <= routes.keys()
    output=[]
    for area,entries in routes.items():
        zh={"Rock":"岩石","Oasis":"绿洲","Cave":"洞窟"}.get(area,area)
        output.append(f"A\t{area}\t{zh}\t{room_ids(code, area)}")
        output.extend(entries)
    print(code,len(routes),len(output)-len(routes),len({r.split("\t")[3] for r in output if r.startswith("W")}))
    Path(f"assets/ironmon/wild{code}.gz").write_bytes(gzip.compress(("\n".join(output)+"\n").encode(),mtime=0))
