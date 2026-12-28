"""Check packaged field IDs without a game, ROM, save file or source checkout."""
import gzip
from pathlib import Path

root=Path(__file__).resolve().parents[1]/"assets"/"ironmon"

def maps(game):
    by_id={}
    with gzip.open(root/f"wild{game}.gz","rt",encoding="utf-8") as stream:
        for line in stream:
            if not line.startswith("A\t"):
                continue
            _,title,_,ids,location=line.rstrip("\n").split("\t")
            if not ids:
                continue
            values=list(map(int,ids.split(",")))
            assert values==sorted(set(values)),(game,title,ids)
            for field in values:
                assert 0<field<65535 and field not in by_id,(game,title,field)
                by_id[field]=(title,int(location))
    return by_id

xy=maps("EKJ")
oras=maps("ECR")
assert xy==maps("EK2") and oras==maps("ECL")
assert (len(xy),len(set(xy.values())))==(48,48)
assert (len(oras),len(set(oras.values())))==(101,96)

# Independent checks against PKMN-NTR Bot_Breeding6 field transitions.
assert xy[0x108]==("Route 7",609) and 0x109 not in xy
assert oras[0x2c]==("Route 117",465) and 0x187 not in oras
assert oras[0xd2]==("Battle Resort",695) and 0x207 not in oras
assert xy[45][0]=="Ambrette Town" and oras[45][0]=="Route 118"

# Shared pages and separate encounter sections must remain distinguishable.
assert oras[38]==oras[39]==("Route 112",460)
assert oras[48]==("Route 120 · East",468)
assert oras[49]==("Route 120 · West",468)
assert oras[14]==("Slateport City",430) and oras[19]==("Mossdeep City",432)
assert oras[26][0].endswith("north oras") and oras[27][0].endswith("south oras")
assert oras[30][0]=="Route 107" and "underwater" in oras[64][0]
assert oras[130][0].endswith("low tide") and oras[132][0]=="Shoal Cave"
assert oras[508][0]=="Mirage Cave · West of Rustboro"
for field in (303,304,305,306,307,308,313,314,315,316,317,322,324,326,327,328):
    assert xy[field][0].endswith(f"unknown area {field}")

for game in ("ECR","ECL"):
    encounters={}
    hordes={}
    with gzip.open(root/f"wild{game}.gz","rt",encoding="utf-8") as stream:
        for line in stream:
            row=line.rstrip("\n").split("\t")
            if row[0]=="A":
                title=row[1]
                fields=[int(k) for k in row[3].split(",") if k]
            else:
                if row[2]=="Horde" and title in ("Route 114","Shoal Cave · B1F","Shoal Cave · b2f"):
                    hordes.setdefault(title,[]).append(tuple(map(int,row[3:7])))
                for field in fields:
                    encounters.setdefault(field,{}).setdefault(row[2],[]).append(row[3:7])
    assert hordes["Route 114"]==[(273 if game=="ECR" else 270,9,9,35),(333,9,9,65)]
    for title in ("Shoal Cave · B1F","Shoal Cave · b2f"):
        assert hordes[title]==[(41,17,17,60),(363,17,17,40)]
    underwater={65,66,68,69,70}
    surface={8,12,13,14,18,19,20,21,41,42,44,45,46,48,49,51,52,132,145,146,162,164,165,210,*range(53,64)}
    for field in surface|underwater:
        methods={"Seaweed"} if field in underwater else {"Surfing","Old Rod","Good Rod","Super Rod"}
        if field in (48,49,164):
            methods.add("Walking")
        for method in methods:
            assert sum(int(r[3]) for r in encounters[field][method])==100,(game,field,method)
    for field,dex in ((48,"72"),(49,"118")):
        assert [dex,"5","5","35"] in encounters[field]["Old Rod"]
        assert [dex,"25","25","35"] in encounters[field]["Good Rod"]
    assert encounters[48]["Walking"]==encounters[49]["Walking"]
    for rod,level in (("Old","15"),("Good","25"),("Super","35")):
        assert ["349",level,level,"5"] in encounters[46][rod+" Rod"]

# Conflicting directions, ambiguous floors, indoor-only city references
# and games with no verified field address must not inherit a nearby map.
assert not set(oras).intersection((191,206,207,463,466,112,176))
assert 343 not in xy
assert all(not maps(game) for game in ("BND","BNE","A2A","A2B"))
for game in ("BND","BNE","A2A","A2B"):
    school=[]
    scans={}
    with gzip.open(root/f"wild{game}.gz","rt",encoding="utf-8") as stream:
        for line in stream:
            row=line.rstrip("\n").split("\t")
            if row[0]=="A":
                location=row[4]
                assert location not in ("196","446"),(game,row)
            elif row[0]=="W" and row[2].startswith("Island Scan"):
                assert row[3] not in scans
                scans[row[3]]=row[2].split(" · ")[1]
            elif row[0]=="W" and row[2]=="Static" and row[3] in ("92","425") and row[4:6]==["19","19"]:
                school.append((location,row[3]))
    assert sorted(school)==([("711","425"),("711","92")] if game.startswith("A2") else []),(game,school)
    assert len(scans)==28 and all(list(scans.values()).count(day)==4 for day in
        "Sunday Monday Tuesday Wednesday Thursday Friday Saturday".split())
    assert scans["4" if game.startswith("A2") else "155"]=="Sunday"
    assert scans["1" if game.startswith("A2") else "152"]=="Friday"
    assert scans["610"]=="Saturday" and scans["468" if game.startswith("BN") else "479"]=="Tuesday"
print("Gen VI XY 48 maps / ORAS 101 maps, Gen VII region and school encounters OK")
