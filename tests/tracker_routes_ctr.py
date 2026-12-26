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
assert (len(oras),len(set(oras.values())))==(74,68)

# Independent checks against PKMN-NTR Bot_Breeding6 field transitions.
assert xy[0x108]==("Route 7",609) and 0x109 not in xy
assert oras[0x2c]==("Route 117",465) and 0x187 not in oras
assert oras[0xd2]==("Battle Resort",695) and 0x207 not in oras
assert xy[45][0]=="Ambrette Town" and oras[45][0]=="Route 118"

# Shared pages and separate encounter sections must remain distinguishable.
assert oras[38]==oras[39]==("Route 112",460)
assert oras[48]==oras[49]==("Route 120",468)
assert oras[26][0].endswith("north oras") and oras[27][0].endswith("south oras")
assert oras[30][0]=="Route 107" and "underwater" in oras[64][0]
assert oras[130][0].endswith("low tide") and oras[132][0]=="Shoal Cave"
assert oras[508][0]=="Mirage Cave · West of Rustboro"
for field in (303,304,305,306,307,308,313,314,315,316,317,322,324,326,327,328):
    assert xy[field][0].endswith(f"unknown area {field}")

# Conflicting directions, ambiguous floors, indoor-only city references
# and games with no verified field address must not inherit a nearby map.
assert not set(oras).intersection((191,206,207,463,466,112,176,19,14))
assert 343 not in xy
assert all(not maps(game) for game in ("BND","BNE","A2A","A2B"))
print("Gen VI XY 48 maps / ORAS 74 maps, four Gen VII tables unmodified OK")
