"""Export Gen VI/VII encounter references from PokéAPI b5b860c2 CSV data."""
from pathlib import Path
import csv
import re
import gzip
import sys
from collections import defaultdict

root = Path(sys.argv[1] if len(sys.argv)>1 else "work/pokeapi-data/data/v2/csv")
out = Path("assets/ironmon")

def read(name):
    with (root/(name+".csv")).open(encoding="utf-8-sig", newline="") as f:
        rows = csv.reader(f)
        next(rows)
        yield from rows

def names(name, language="9"):
    return {k: text.strip() for k, lang, text, *_ in read(name) if lang == language and text.strip()}

english = {k:tag.replace("-"," ").title() for k,_,tag in read("locations")}; english.update(names("location_names"))
chinese = names("location_names","12")
areas = {k:(loc,tag) for k,loc,_,tag in read("location_areas")}
sections = names("location_area_prose")
methods = {k:key.replace("-"," ").title() for k,key,_ in read("encounter_methods")}
methods.update({"1":"Walking","5":"Surfing","6":"RockSmash","20":"Static","33":"SOS"})
slots = {k:m for k,_,m,*_ in read("encounter_slots")}
rarity = {k:int(rate) for k,_,_,_,rate in read("encounter_slots")}
never = {eid for eid,_,_,locked,_ in read("encounter_pokemon_details") if locked=="1"}
species = {k:int(n) for k,_,n,*_ in read("pokemon")}
conditions = {k:tag for k,_,tag,_ in read("encounter_condition_values")}; conditions.update(names("encounter_condition_value_prose"))
by_id = defaultdict(list)
for eid, cid in read("encounter_condition_value_map"):
    by_id[eid].append(conditions[cid])
versions = dict(enumerate("EKJ EK2 ECR ECL BND BNE A2A A2B".split(),23))
tables = defaultdict(lambda:defaultdict(set))
groups = defaultdict(list)
for eid, v, area, slot, mon, low, high in read("encounters"):
    v=int(v)
    if v not in versions:
        continue
    key=methods[slots[slot]]
    if by_id[eid]:
        key+=" · "+" / ".join(sorted(by_id[eid]))
    assert 0<int(low)<=int(high)<=100 and 0<species[mon]<=(721 if v<=26 else 802 if v<=28 else 807), (v,mon,low,high)
    entry=(key,species[mon],int(low),int(high),eid in never)
    tables[v][area].add(entry)
    groups[v,area,methods[slots[slot]]].append((entry,slot))

# A slot weight describes the species within one method, not the probability
# of triggering the encounter. Do not combine conditional or shared rolls.
rates = defaultdict(int)
for (v,area,method), rows in groups.items():
    if method not in ("Walking","Surfing","Old Rod","Good Rod","Super Rod","RockSmash",
                      "Yellow Flowers","Red Flowers","Purple Flowers","Rough Terrain","Seaweed","Bubbling Spots",
                      "Horde","Ceiling Ambush","Ground Ambush","Sky Ambush","Rustling Bush Ambush"):
        continue
    if any(entry[0]!=method for entry,_ in rows) or len({slot for _,slot in rows})!=len(rows):
        continue
    if sum(rarity[slot] for _,slot in rows)!=100 or any(rarity[slot]<=0 for _,slot in rows):
        continue
    for entry,slot in rows:
        rates[v,area,entry]+=rarity[slot]

# Cross-check merged PokéAPI walking rows against the version-specific
# species and level sets in 3DSRNGTool. Only unambiguous partitions qualify.
ref=Path("work/ref-3DSRNGTool_CHN/3DSRNGTool/Gen7/Gen7Encounter")
definitions=(ref/"EncounterArea7.cs").read_text(encoding="utf-8-sig")
locations=(ref/"LocationTable7.cs").read_text(encoding="utf-8-sig")
parts=defaultdict(set)
patterns=[list(map(int,row.split(","))) for row in re.findall(r"new byte\[\]\s*\{([\d,]+)\}",definitions)]
assert len(patterns)==50
for name,first in (("SM",27),("USUM",29)):
    section=definitions.split("class EncounterArea_"+name+" ")[1].split("public class")[0]
    def mapping(field):
        body=section.split(field+" =>")[1].split("};")[0]
        return {int(i):int(j) for i,j in re.findall(r"\{\s*(\d+),\s*(\d+)\s*\}",body)}
    night,moon=mapping("Day2Night"),mapping("Sun2Moon")
    section=locations.split("[] "+name+"Table =")[1].split("};")[0]
    section=re.sub(r"//.*","",section)
    for block in section.split("new EncounterArea_"+name)[1:]:
        def number(key,fallback):
            found=re.search(r"\b"+key+r"\s*=\s*(-?\d+)",block)
            return int(found[1]) if found else fallback
        low=number("LevelMin",0)
        high=number("LevelMax",low+3)
        reverse=bool(re.search(r"Reverse\s*=\s*true",block))
        ids=re.search(r"Species\s*=\s*new\[\]\s*\{([^}]+)",block)
        if not ids or not low: continue
        pattern,*values=map(int,re.findall(r"\d+",ids[1]))
        weights=(10,10,20,20,10,10,10,5,4,1) if number("Location",0)+256*number("idx",0)==1190 else (20,20,10,10,10,10,10,5,4,1)
        if pattern>=len(patterns) or max(patterns[pattern])>len(values): continue
        for version in (first,first+1):
            diff=number("lvldiff",0) if version!=first else 0
            def expand(dark):
                ids=[night.get(n,n) if dark!=reverse else n for n in values]
                counts=defaultdict(int)
                for index,weight in zip(patterns[pattern],weights):
                    n=ids[index-1]
                    counts[(moon.get(n,n) if (version!=first)!=reverse else n)&2047]+=weight
                return frozenset(counts.items())
            day,dusk=expand(False),expand(True)
            parts[version,low+diff,high+diff,day|dusk].add((day,dusk))

for (v,area,method), rows in groups.items():
    if v<27 or method!="Walking" or any(e[0]!=method or e[4] for e,s in rows): continue
    if len({e[1] for e,s in rows})!=len(rows) or len({e[2:4] for e,s in rows})!=1: continue
    lo,hi=rows[0][0][2:4]
    variants=parts.get((v,lo,hi,frozenset((e[1],rarity[s]) for e,s in rows)),set())
    if len(variants)!=1: continue
    day,dusk=map(dict,next(iter(variants)))
    if day==dusk: continue
    if any(sum(rarity[s] for e,s in rows if e[1] in period)!=100 for period in (day,dusk)): continue
    for e,s in rows:
        tables[v][area].remove(e)
        for label,period in (("Day",day),("Night",dusk)):
            if e[1] in period:
                timed=(method+" · "+label,*e[1:])
                tables[v][area].add(timed)
                rates[v,area,timed]=rarity[s]

for version, code in versions.items():
    lines=[]
    for area in sorted(tables[version],key=int):
        loc,tag=areas[area]
        section=sections.get(area,tag.replace("-"," "))
        en=english[loc]
        if section.casefold().replace("road ", "route ") == en.casefold():
            section=""
        elif section.casefold().startswith(en.casefold()+" "):
            section=section[len(en):].strip()
            if section.startswith("(") and section.endswith(")"):
                section=section[1:-1]
        suffix=(" · "+section) if section else ""
        lines.append(["A",en+suffix,chinese.get(loc,en)+suffix,"",loc])
        for entry in sorted(tables[version][area]):
            method,dex,lo,hi,locked=entry
            lines.append(["W","never" if locked else "",method,str(dex),str(lo),str(hi),str(rates.get((version,area,entry),""))])
    assert lines and all(not any(c in field for c in "\t\n\r") for row in lines for field in row)
    data="".join("\t".join(row)+"\n" for row in lines).encode()
    (out/("wild"+code+".gz")).write_bytes(gzip.compress(data,mtime=0))
    print(code,len(tables[version]),len(lines)-len(tables[version]))
