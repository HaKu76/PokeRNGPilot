"""Export local checkouts of PokeLua, PokéFinder and NDS Ironmon Tracker."""
from pathlib import Path
import re
import shutil
import sys

real, pf, tracker = map(Path, sys.argv[1:4])
out = Path("assets/ironmon")


def write(name, rows):
    (out / name).write_text("".join(row + "\n" for row in rows), encoding="utf-8")


profiles = []
for game, versions in dict(DP=["ADA","APA"], Pt=["CPU"], HGSS=["IPK","IPG"],
                           BW=["IRB","IRA"], B2W2=["IRE","IRD"]).items():
    gen = 5 if game in ["BW","B2W2"] else 4
    source = (real / f"Gen {gen}/DeSmuMe/{game}_RNG_DeSmuMe.lua").read_text(encoding="utf-8")
    sections = re.split(r"if gameLanguageCode == 0x([0-9A-F]+) then", source)
    for lang, body in zip(sections[1::2],sections[2::2]):
        lang = chr(int(lang,16))
        for index, version in enumerate(versions):
            for base in range(2 if game == "DP" and lang == "J" else 1):
                def read(name):
                    line = re.search(r"^ "+name+r" = (.*)", body, re.M)[1]
                    addr, *extra = [int(n,16) for n in re.findall(r"0x[0-9A-Fa-f]+",line)]
                    if "isBaseVersion" in line:
                        return addr if base else extra[0]
                    if "HeartGold" in line:
                        return extra[0] if index else addr
                    if "getGameAddrOffset" in line:
                        if index == (0 if '"Black"' in line else 1):
                            addr += extra[0]
                    return addr

                if gen == 4:
                    party, enemy, owner = dict(DP=(0xd2ac,0x59d88,0x288),Pt=(0xd094,0x58e3c,0x8c),
                                               HGSS=(0xd088,0x5c048,0x84))[game]
                    fields = [read("pidPointerAddr"), party, enemy+(0x44 if lang=="K" else 0),
                              read("trainerIDsPointerAddr"), owner]
                else:
                    fields = [0, read("partyAddr"), read("enemyAddr"), 0, read("trainerIDsAddr")]
                fields += [read("currentSeedAddr")]
                profiles.append(version+lang+("*" if base else "")+" "+" ".join(map(str,fields)))
assert len(profiles) == len(set(r.split()[0] for r in profiles)) == 65
write("nds.txt", profiles)

for gen, game, size, count in [(4,"pt",44,493),(5,"b2w2",76,649)]:
    raw = (pf/f"Personal/Gen{gen}/personal_{game}.bin").read_bytes()
    species = []
    for n in range(1,count+1):
        rec = raw[n*size:(n+1)*size]
        types = [t - int(gen==4 and t>9) for t in rec[6:8]]
        offset = 24 if gen == 5 else 22
        first, second = rec[offset:offset+2]
        species.append(" ".join(map(str,[n,sum(rec[:6]),*types,first,second or first])))
    write(f"species{gen}.txt",species)
    source = (tracker/"constants/MoveData.lua").read_text(encoding="utf-8")
    moves = []
    for n, block in re.findall(r'id = "(\d+)",(.*?)description =',source,re.S):
        if int(n)<1 or int(n)>(467 if gen==4 else 559):
            continue
        assert int(n)==len(moves)+1,(n,len(moves))
        def field(name):
            part = re.search(name+r" = (.*?)(?:,\s*\n\s*\w+ = )",block+"description = ",re.S)[1]
            vals = re.findall(r'POKEMON_TYPES\.(\w+)' if name=='type' else r'"(\d+)"|Graphics\.TEXT\.\w+',part)
            return (vals[gen-1] if len(vals)>=gen else vals[-1] if vals else "") or "0"
        moves.append(" ".join(field(s) for s in ["type","power","pp","accuracy"]))
    assert len(moves)==(467 if gen==4 else 559)
    # Keep the original type labels, including Hidden Power's placeholder.
    # Reapply cartridge values when regenerating from the tracker source.
    for move, power in {67:0,71:20,284:150,323:150,**({251:0} if gen==5 else {})}.items():
        fields=moves[move-1].split()
        fields[1]=str(power)
        moves[move-1]=" ".join(fields)
    for move in (171,262):
        fields=moves[move-1].split()
        fields[3]="100"
        moves[move-1]=" ".join(fields)
    write(f"moves{gen}.txt",moves)

(out/"nds").mkdir(exist_ok=True)
for i in range(387,650):
    shutil.copyfile(tracker/f"images/pokemonIconSets/defaultIconSet/{i}.png",out/f"nds/{i}.png")
for name in ["HGSS","DPPT","BW","BW2"]:
    for f in (tracker/"images/icons").glob(name+"_badge*.png"):
        shutil.copyfile(f,out/f.name)
