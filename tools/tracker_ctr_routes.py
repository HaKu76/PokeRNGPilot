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
regions = {k:region for k,region,_ in read("locations")}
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
school_duplicates = []
for eid, v, area, slot, mon, low, high in read("encounters"):
    v=int(v)
    if v not in versions:
        continue
    key=methods[slots[slot]]
    if by_id[eid]:
        key+=" · "+" / ".join(sorted(by_id[eid]))
    assert 0<int(low)<=int(high)<=100 and 0<species[mon]<=(721 if v<=26 else 802 if v<=28 else 807), (v,mon,low,high)
    entry=(key,species[mon],int(low),int(high),eid in never)
    # Sun's area 388 entries are Hoenn's New Mauville. USUM area 1194
    # points at Sinnoh's school and duplicates Alola area 1038.
    if v==27 and area=="388" and eid in {"62497","62500","62503","62505","62507"}:
        continue
    if v in (29,30) and area=="1194":
        school_duplicates.append((v,entry))
        continue
    expected_region="6" if v<=24 else "3" if v<=26 else "7"
    assert regions[areas[area][0]]==expected_region,(eid,v,area,entry)
    # SM LocationTable7 splits the two grass areas merged in PokéAPI.
    # Reuse the USUM school area id, but never its encounters or levels.
    if v in (27,28) and area=="1036" and key=="Walking" and (low,high)==("6","8"):
        assert entry[1] in (52,81,88)
        area="1038"
    tables[v][area].add(entry)
    groups[v,area,methods[slots[slot]]].append((entry,slot))

for v,entry in school_duplicates:
    assert entry in tables[v]["1038"],(v,entry)

# A slot weight describes the species within one method, not the probability
# of triggering the encounter. Do not combine conditional or shared rolls.
rates = defaultdict(int)
for (v,area,method), rows in groups.items():
    # Alola quest-only Ultra Beasts can occupy an entire "all areas"
    # table. A lone 100-weight slot is not a guaranteed grass encounter.
    if v>=27 and method=="Walking" and any(e[2]==e[3] and rarity[s]==100 for e,s in rows):
        continue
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
    if v<27 or method!="Walking": continue
    # Fixed-level special encounters may share an area and method with a
    # complete grass table. Never include them in ordinary slot weights.
    pool=[(e,s) for e,s in rows if rarity[s]!=100 or e[2]!=e[3]]
    if not pool or any(e[0]!=method or e[4] for e,s in pool): continue
    if len({e[2:4] for e,s in pool})!=1: continue
    lo,hi=pool[0][0][2:4]
    combined=frozenset((e[1],rarity[s]) for e,s in pool)
    if len(combined)!=len(pool): continue
    variants=parts.get((v,lo,hi,combined),set())
    if len(variants)!=1: continue
    day,dusk=next(iter(variants))
    if day==dusk:
        # The special fixed-level row is independent, not another slot.
        for entry,_ in pool:
            rates[v,area,entry]=dict(day)[entry[1]]
        continue
    if any(sum(rate for _,rate in period)!=100 for period in (day,dusk)): continue
    for entry in {e for e,s in pool}:
        tables[v][area].remove(entry)
    for label,period in (("Day",day),("Night",dusk)):
        for dex,weight in period:
            timed=(method+" · "+label,dex,lo,hi,False)
            tables[v][area].add(timed)
            rates[v,area,timed]=weight

# Reference cases where a species remains present with a different weight.
for v,area,dex,day_rate,night_rate in ((27,"1046",731,15,25),(28,"1046",731,15,25),
                                       (29,"1116",427,20,30),(30,"1116",427,20,30)):
    actual={e[0]:rates[v,area,e] for e in tables[v][area] if e[1]==dex}
    assert actual=={"Walking · Day":day_rate,"Walking · Night":night_rate}, (v,area,actual)
for v,area,dex in ((27,"1101",798),(28,"1101",797),(29,"1116",806),
                   (27,"1163",796),(28,"1163",796),(27,"1164",798)):
    special=[e for e in tables[v][area] if e[1]==dex and e[0].startswith("Walking")]
    assert len(special)==1 and special[0][0]=="Walking" and not rates.get((v,area,special[0]))

for v in (27,28):
    school=tables[v]["1038"]
    assert {(e[1],e[2],e[3],rates[v,"1038",e]) for e in school}=={(81,6,8,50),(52,6,8,30),(88,6,8,20)}
    assert all(e[2:4]==(5,7) for e in tables[v]["1036"] if e[0].startswith("Walking"))
    assert any(e[0]=="Surfing" for e in tables[v]["1036"])

# A mixed horde is one roll with five members. Match all three Slot weights
# to both sources before labelling a group. Do not infer missing slots.
ref6=ref.parents[1]/"Gen6"/"Gen6Encounter"
horde_maps=(ref6/"LocationTable6.cs").read_text(encoding="utf-8-sig").split("#region Horde")[1].split("#endregion")[0]
horde_data=(ref6/"HordeArea6.cs").read_text(encoding="utf-8-sig")
hordes={}
oras_horde_rates=defaultdict(list)
for family,first,left,right in (("XY",23,"XList","YList"),("ORAS",25,"ORList","ASList")):
    source=horde_data.split("public class HordeArea_"+family)[1].split("public class")[0]
    def dex_list(field):
        return list(map(int,source.split(field+" = {")[1].split("}")[0].split(",")))
    changes=dict(zip(dex_list(left),dex_list(right),strict=True))
    specials=[list(map(int,s.split(","))) for s in re.findall(r"new\[\] \{ ([0-9, ]+)\}",source)]
    assert len(specials)==(7 if family=="XY" else 3)
    for loc,trio in re.findall(r"new HordeArea_"+family+r"\s+\{\s+Location = (\d+),[^\n]*\n\s+Species = new\[\] \{([^}]+)",horde_maps):
        for version in (first,first+1):
            composition={}
            for index,(rate,dex) in enumerate(zip((60,35,5),map(int,trio.split(",")),strict=True)):
                members=[dex]*5
                for main,alt,pos,slot,*location in specials:
                    if dex==main and index==slot and (not location or int(loc)==location[0]):
                        members[pos]=alt
                if version!=first:
                    members=[changes.get(n,n) for n in members]
                for n in set(members):
                    composition[rate,n]=members.count(n)
            if len(composition)==4:
                hordes[version,tuple(sorted(composition))]=composition
            elif family=="ORAS" and loc in ("230","300"):
                weights=defaultdict(int)
                for (weight,n),count in composition.items():
                    assert count==5
                    weights[n]+=weight
                oras_horde_rates[version,loc].append(dict(weights))

# PokéAPI duplicates Swablu's 5% slot in its combined 65% and omits
# Spheal's last 5% on two cave floors. Require a unique matching table
# with the same species, level and at least one corroborating weight.
for area,location,level in (("406","230",9),("386","300",17),("1205","300",17)):
    for v in (25,26):
        rows=groups[v,area,"Horde"]
        assert all(e[0]=="Horde" and e[2]==e[3]==level for e,_ in rows)
        observed={(e[1],rarity[s]) for e,s in rows}
        candidates=[table for table in oras_horde_rates[v,location]
                    if set(table)=={n for n,_ in observed} and observed.intersection(table.items())]
        assert len(candidates)==1 and sum(candidates[0].values())==100
        for entry,_ in rows:
            rates[v,area,entry]=candidates[0][entry[1]]
horde_rows={}
for (v,area,method),rows in groups.items():
    if method!="Horde" or v>26 or len(rows)!=4:
        continue
    keys=[(rarity[s],e[1]) for e,s in rows]
    composition=hordes.get((v,tuple(sorted(keys))))
    if not composition or any(e[0]!=method or e[2]!=e[3] for e,s in rows):
        continue
    ordered=[]
    for weight in (60,35,5):
        group=[(composition[weight,e[1]],e) for e,s in rows if rarity[s]==weight]
        assert sum(n for n,e in group)==5 and len({e[2] for n,e in group})==1
        ordered.extend((e,weight,n) for n,e in sorted(group,reverse=True))
    horde_rows[v,area]=ordered
assert [sum(k[0]==v for k in horde_rows) for v in range(23,27)]==[10,10,3,3]

# Check both directions of the version swap, including the rare member.
for v,area,weight,main,alt in ((23,"716",5,311,312),(23,"719",35,335,336),(25,"402",5,312,311)):
    for game in (v,v+1):
        counts={e[1]:n for e,w,n in horde_rows[game,area] if w==weight}
        assert counts==({main:4,alt:1} if game==v else {main:1,alt:4})

# Hoenn has no PokéAPI Rock Smash rows outside the Mirage areas.
# The tool specifies a location, not a floor or tide, for the two caves.
rock_data=(ref6/"LocationTable6.cs").read_text(encoding="utf-8-sig").split("RockSmash_ORAS =")[1].split("RockSmash_XY =")[0]
wild_rng=(ref6.parents[1]/"Core"/"WildRNG.cs").read_text(encoding="utf-8-sig")
weights=list(map(int,re.search(r"\{ ([\d,]+) \}, // Rock Smash",wild_rng)[1].split(",")))
assert weights==[50,30,15,4,1]
rock_areas={194:"352",224:"403",230:"406",274:"360",280:"900437",294:"376",300:"900445"}
rock_sections={"900437":"437","900445":"445"}
for area,loc in rock_sections.items():
    assert area not in areas
    areas[area]=(loc,"Rock Smash")
seen=set()
for key,title,mon_ids,levels in re.findall(r"Location = (\d+), // ([^\n]+)\n\s+Species = new\[\]\{ (.*?) \},\s+Level = new byte\[\]\{ (.*?) \}",rock_data):
    if int(key) not in rock_areas:
        assert title.startswith("Mirage ")
        continue
    area=rock_areas[int(key)]
    assert area not in seen and english[areas[area][0]]==title, (area,title)
    seen.add(area)
    for v in (25,26):
        assert not any(e[0].startswith("RockSmash") for e in tables[v][area])
        for dex,level,weight in zip(map(int,mon_ids.split(",")),map(int,levels.split(",")),weights,strict=True):
            assert 1<=dex<=721 and 1<=level<=100
            entry=("RockSmash",dex,level,level,False)
            tables[v][area].add(entry)
            rates[v,area,entry]+=weight
        assert sum(rates[v,area,e] for e in tables[v][area] if e[0]=="RockSmash")==100
assert seen==set(rock_areas.values())

# SOSAllies.getAllies and getWeatherAllies (3DSRNGTool). Only annotate
# existing PokéAPI encounters, retaining method, section, levels and locks.
# Castform is a fallback for multiple weather rolls, not a rain-only ally.
sos_rules={
    "Route 4":{196:"Day",197:"Night"},
    "Route 6":{196:"Day",197:"Night"},
    "Malie Garden":{61:"Rain",62:"Rain · Day",186:"Rain · Night"},
    "Route 17":{704:"Rain"},
    "Lush Jungle":{704:"Rain"},
    "Exeggutor Island":{705:"Rain"},
    "Tapu Village":{582:"Hail"},
    "Mount Lanakila":{582:"Hail",583:"Hail",584:"Hail"},
    "Haina Desert":{444:"Sandstorm"},
}
for place in ("Route 15","Hau'oli City","Melemele Sea"):
    sos_rules[place]={367:"Night",368:"Day"}
for version in range(27,31):
    for area,entries in tables[version].items():
        conditions_here=sos_rules.get(english[areas[area][0]],{})
        original=entries.copy()
        for entry in original:
            method,dex,lo,hi,locked=entry
            if method not in ("SOS","Sos From Bubbling Spot") or dex not in conditions_here:
                continue
            if dex in (196,197,367,368,62,186):
                partner={196:197,197:196,367:368,368:367,62:186,186:62}[dex]
                assert (method,partner,lo,hi,locked) in original
            assert (version,area,entry) not in rates
            entries.remove(entry)
            entries.add((method+" · "+conditions_here[dex],dex,lo,hi,locked))

def location_names(language):
    path=ref.parent.parent/"Resources"/"text"/f"text_Location_sm_{language}.txt"
    return path.read_text(encoding="utf-8-sig").splitlines()

# TinyFinder_CHN bf5d1645 Location.Map is the live Gen VI field ID, not a
# PokéAPI area/location ID. PKMN-NTR's Bot_Breeding6 checks three of these
# on exiting Day Care (XY 0x108, ORAS 0x2C and 0xD2).
tiny=Path("work/ref-TinyFinder_CHN/TinyFinder/Database")

def field_maps(family):
    data=(tiny/f"Locations{family}.cs").read_text(encoding="utf-8-sig")
    rows=re.findall(r'Name = "([^"]+)",\s*Map = (\d+)',data)
    names_by_map={int(k):name for name,k in rows}
    assert len(names_by_map)==len(rows)==(41 if family=="XY" else 121)
    slots=(tiny/f"Table{family}.cs").read_text(encoding="utf-8-sig")
    by_map={}
    for k,body in re.findall(r'case (\d+):(.+?)break;',slots,re.S):
        tables=re.findall(r'ushort\[\]\s*\{([^}]+)\}',body)
        by_map[int(k)]={int(n) for row in tables for n in re.findall(r'\d+',row)}
    assert names_by_map.keys()<=by_map.keys()
    return names_by_map,by_map

xy_maps,xy_species=field_maps("XY")
oras_maps,oras_species=field_maps("ORAS")
assert xy_maps[0x108]=="Route 7" and oras_maps[0x2c]=="Route 117" and oras_maps[0xd2]=="Battle Resort"

def map_title(name):
    if name.startswith("M. "):
        base,where=name.split(" - ")
        where=re.sub(r"of (\d+)$",r"of Route \1",where)
        where=where.replace("Southeast","South East").replace("Northeast","North East")
        return ("Mirage "+base[3:]+" · "+where).casefold()
    return name.replace(" - "," · ").casefold()

# Non-identical spellings and aggregate pages. Never infer an arbitrary
# floor, or redirect an outdoor map to a city's indoor gift encounter.
assert areas["385"]==("445","high-tide") and areas["1204"]==("445","low-tide")
aliases={
    "Pokémon Village":"Pokémon Village · Pokemon Village",
    "Mt. Pyre - Outside":"Mt. Pyre · Mount Pyre (outside)",
    "Mt. Pyre - Summit":"Mt. Pyre · Mount Pyre (summit)",
    "Route 104 - North":"Route 104 · north oras",
    "Route 104 - South":"Route 104 · south oras",
    "Route 107 - Underwater":"Route 107 · Road 107 (underwater)",
    "Route 111 - Desert":"Route 111",
    "Route 112 - North":"Route 112", "Route 112 - South":"Route 112",
    "Route 120 - East":"Route 120", "Route 120 - West":"Route 120",
    "Seafloor Cavern - Entrance":"Seafloor Cavern",
    "Seafloor Cavern - 1, 2, 4":"Seafloor Cavern",
    "Seafloor Cavern - 5, 6":"Seafloor Cavern",
    "Seafloor Cavern - 3, 7, 8, 9":"Seafloor Cavern",
    "Shoal Cave - High tide":"Shoal Cave",
    "M. Island - North of 124":"Mirage Island · Route 124",
    "M. Island - South of 132":"Mirage Island · Route 132",
    "M. Island - West of Dewford":"Mirage Island · West Of Dewford Town",
}

def route_maps(version,lines):
    if version>26:
        return
    xy=version<=24
    locations,slots=(xy_maps,xy_species) if xy else (oras_maps,oras_species)
    titles={}
    found=defaultdict(set)
    for row in lines:
        if row[0]=="A":
            title=row[1].casefold()
            assert title not in titles
            titles[title]=row
        else:
            found[title].add(int(row[3]))
    links={}
    for field,name in locations.items():
        title=map_title(aliases.get(name,name))
        if title in titles:
            # Version-exclusive tables may have additional species. Reject
            # conflicting directions, even if the species are identical.
            if name.startswith("M. "):
                assert found[title] and found[title]<=slots[field],(version,name,title)
            links[field]=title
    if xy:
        # These cave sections have numbered PokéAPI prose labels but no
        # floor labels. Verify the name, a matching field number in the same
        # cave and a shared encounter before accepting additional sections.
        anchored={n.split(" - ")[0].casefold() for k,n in locations.items()
                  if n.split(" - ")[0].casefold()+" · unknown area "+str(k) in titles}
        for title in titles:
            numbered=re.fullmatch(r"(.+) · unknown area (\d+)",title)
            if numbered:
                cave,number=numbered.groups()
                field=int(number)
                assert field not in links
                base={k for k,n in locations.items() if n.split(" - ")[0].casefold()==cave}
                assert cave in anchored and (field not in locations or field in base)
                assert found[title] & set.union(*(slots[k] for k in base)),title
                links[field]=title
    grouped=defaultdict(list)
    for field,title in sorted(links.items()):
        grouped[title].append(str(field))
    for title,ids in grouped.items():
        titles[title][3]=",".join(ids)

# Fill missing ORAS water encounters from TinyFinder. Preserve separate
# indoor gift pages, surface routes and underwater maps. Do not mix in DexNav.
water_source=(tiny/"TableORAS.cs").read_text(encoding="utf-8-sig")
water_cases={int(k):body for k,body in re.findall(r"case (\d+):(.+?)break;",water_source,re.S)}
slot_data=(tiny/"Data.cs").read_text(encoding="utf-8-sig").split("SlotDistribution =")[1].split("};")[0]
slot_weights={len(row):row for row in (list(map(int,s.split(","))) for s in
    re.findall(r"new int\[\]\s*\{ ([\d,]+) \},\s*// (?:Wild /|Horde /|Rock Smash /)",slot_data))}
assert slot_weights=={3:[60,35,5],5:[50,30,15,4,1],12:[10]*9+[5,4,1]}
water_pages={8:484,12:485,13:429,14:430,19:432,20:433,21:434,
             51:470,145:693,162:579,164:580}
water_pages.update({k:k+419 for k in range(53,64)})
submerged={65:472,66:474,68:476,69:477,70:478}
water_pages.update(submerged)
water_methods={"Surf":"Surfing","Old":"Old Rod","Good":"Good Rod","Super":"Super Rod"}
def water_rows(field):
    body=water_cases[field]
    def series(key):
        matches=re.findall(r"loc\."+key+r"\s*=\s*new \w+\[\]\s*\{([^}]+)\}",body)
        assert len(matches)==1,(field,key)
        return list(map(int,matches[0].split(",")))
    methods={"Grass":"Seaweed"} if field in submerged else water_methods
    if field in (48,49):
        methods={**methods,"Long":"Walking"}
    if field==164:
        methods={**methods,"Cave":"Walking"}
    for key,method in methods.items():
        ids=series(key+"Table")
        levels=series("WildLevel" if key in ("Grass","Cave","Long") else key+"Level")
        weights=slot_weights[12 if key in ("Grass","Cave","Long") else 5 if key=="Surf" else 3]
        merged=defaultdict(int)
        for dex,level,weight in zip(ids,levels,weights,strict=True):
            assert 0<dex<=721 and 0<level<=100
            merged[dex,level]+=weight
        for (dex,level),weight in sorted(merged.items()):
            yield ["W","",method,str(dex),str(level),str(level),str(weight)]

def add_oras_water(version,lines):
    for field,location in water_pages.items():
        loc=str(location)
        name=oras_maps[field]
        base=name.split(" - ")[0]
        assert english[loc]==base,(field,english[loc],base)
        suffix=name[len(base):].replace(" - "," · ")
        lines.append(["A",base+suffix,chinese.get(loc,base)+suffix,"",loc])
    route_maps(version,lines)
    pages=[]
    for row in lines:
        if row[0]=="A":
            pages.append([row])
        else:
            pages[-1].append(row)
    lines.clear()
    for page in pages:
        ids=page[0][3]
        if ids=="48,49":
            for field in (48,49):
                header=page[0].copy()
                suffix=" · "+oras_maps[field].split(" - ")[1]
                header[1]+=suffix
                header[2]+=suffix
                header[3]=str(field)
                lines.append(header)
                lines.extend(page[1:])
                lines.extend(water_rows(field))
            continue
        if ids:
            fields=list(map(int,ids.split(",")))
            if fields[0] in water_pages or fields[0] in {18,41,42,44,45,46,52,132,146,165,210}:
                extra=list(water_rows(fields[0]))
                assert all(list(water_rows(k))==extra for k in fields[1:])
                assert not {r[2] for r in page[1:]} & {r[2] for r in extra}
                page.extend(extra)
        lines.extend(page)

names_en,names_zh=location_names("en"),location_names("zh")
# PKMW7 lists each island's seven encounters Sunday first, SM then USUM.
# Cross-checked against https://bulbapedia.bulbagarden.net/wiki/QR_Scanner
scan_blocks=(ref.parent/"PKMW7.cs").read_text(encoding="utf-8-sig").split('Text = "Island Scan"')[1:]
assert len(scan_blocks)==2
week="Sunday Monday Tuesday Wednesday Thursday Friday Saturday".split()
for version, code in versions.items():
    lines=[]
    scan_days={}
    if version>=27:
        scan_block=scan_blocks[int(version>=29)].split("Text =",1)[0]
        scan_ids=[int(x) for x in re.findall(r"Species = (\d+)",scan_block) if int(x)]
        assert len(scan_ids)==len(set(scan_ids))==28
        scan_days={dex:week[i%7] for i,dex in enumerate(scan_ids)}
        assert {e[1] for rows in tables[version].values() for e in rows if e[0]=="Island Scan"}==set(scan_ids)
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
        zh_suffix=" · 碎岩" if area in rock_sections else suffix
        if area in ("1036","1038"):
            index=231 if area=="1038" else 7
            suffix=" · "+names_en[index]
            zh_suffix=" · "+names_zh[index]
        lines.append(["A",en+suffix,chinese.get(loc,en)+zh_suffix,"",loc])
        mixed=horde_rows.get((version,area))
        for entry in sorted(tables[version][area]):
            if mixed and entry[0]=="Horde":
                if entry==min(e for e,_,_ in mixed):
                    for e,weight,count in mixed:
                        lines.append(["W","never" if e[4] else "",e[0],str(e[1]),str(e[2]),str(e[3]),"",str(weight),str(count)])
                continue
            method,dex,lo,hi,locked=entry
            if method=="Island Scan":
                method+=" · "+scan_days[dex]
            lines.append(["W","never" if locked else "",method,str(dex),str(lo),str(hi),str(rates.get((version,area,entry),""))])
    if version in (25,26):
        add_oras_water(version,lines)
    else:
        route_maps(version,lines)
    assert lines and all(not any(c in field for c in "\t\n\r") for row in lines for field in row)
    data="".join("\t".join(row)+"\n" for row in lines).encode()
    target=out/("wild"+code+".gz")
    if not target.exists() or gzip.decompress(target.read_bytes())!=data:
        target.write_bytes(gzip.compress(data,mtime=0))
    pages=sum(row[0]=="A" for row in lines)
    print(code,pages,len(lines)-pages)
