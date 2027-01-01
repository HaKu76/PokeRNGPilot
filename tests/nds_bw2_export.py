"""Export verified Japanese B2/W2 batteries for acceptance.

python -B tests/nds_bw2_export.py
"""
import hashlib
import json
import struct

from nds_acceptance import (FOSSILS5, LAB, ROOT, ROUTES, bird_record, check_gift5, check_starter5,
                            field_record, relic_record, unique_items)
from nds_bw2_birds import BIRDS, HAKU, positioned, shiny_charm, validate
from nds_bw2_jelly import positioned as in_relic_castle, surfing
from nds_bw2_museum import BASES, prepare
from nds_bw2_route import BATTERY, require, rom_for
from nds_bw2_sword_entry import field_battery, player
from nds_bw2_swords import route
from nds_bw2_mushrooms import TEMPLATES as FUNGI
from nds_bw2_lakes import FACING as LAKES
from nds_bw2_chambers import ROOMS, team as chamber_team


def save_copy(code, scene, data):
    name = rom_for(code, 1).with_suffix(".sav").name
    path = ROOT / "work/NDS-acceptance" / code / scene / name
    require(path.resolve() == path, f"Unexpected destination: {path}")
    path.parent.mkdir(exist_ok=True, parents=True)
    if not path.exists():
        with path.open("xb") as stream:
            stream.write(data)
    require(path.read_bytes() == data and path.stat().st_nlink == 1,
            f"Existing battery differs or is linked, not overwritten: {path}")
    print(path.relative_to(ROOT), len(data), "bytes")


def export_office(code, routes, names, slot, dex, level):
    key=f"{code}/static-1-2-{slot}-{dex}"
    if key not in routes:
        return
    row=routes[key]
    check_gift5(key,row)
    image=ROOT/"assets/guides"/(key+".png")
    require(hashlib.sha256(image.read_bytes()).hexdigest()==row["screenshot_sha256"],
            f"Unexpected office screenshot: {key}")
    raw=(LAB/"relic"/code/str(slot)/"room.sav").read_bytes()
    data=in_relic_castle(code,raw,slot)
    for base in BASES:
        require(struct.unpack_from("<HH",data,base+0x19414)==(row["tid"],row["sid"])
                and data[base+0x18e04]+1==row["party_slot"],"Unexpected office save")
    require(row["level"]==level,"Wrong office gift level")
    save_copy(code,f"{dex}-{names[dex-1]}-Lv{level}",data)


def export_fossils(code, routes, names):
    # Skip untested templates. A recorded but inconsistent run must fail.
    for slot, dex in enumerate(FOSSILS5):
        key = f"{code}/static-1-1-{slot}-{dex}"
        if key not in routes:
            continue
        row = routes[key]
        check_gift5(key, row)
        image = ROOT / "assets/guides" / (key + ".png")
        require(row["level"] == 25 and row["party_frame"] == row["checkpoints"]["after"]["frame"]
                and hashlib.sha256(image.read_bytes()).hexdigest() == row["screenshot_sha256"],
                f"Unexpected museum record: {key}")
        data = prepare(code, dex)
        for base in BASES:
            require(data[base+0x19404:base+0x1940e] == data[base+0x23ba4:base+0x23bae] == HAKU
                    and struct.unpack_from("<HH", data, base+0x19414) == (row["tid"], row["sid"])
                    and data[base+0x18e04] + 1 == row["party_slot"],
                    f"Unexpected museum trainer or party: {key}")
        save_copy(code, f"{dex}-{names[dex-1]}", data)


def check_battle(code, scene, slot, row, observed):
    # A planned launch adds metadata outside the replayed field observation.
    require({k: v for k, v in row.items() if k != "launch"} == observed,
            f"Unverified field battle: {code}/{scene}")
    if "launch" in row:
        launch = row["launch"]
        expected = {k: observed[k] for k in (
            "initial_seed", "seed_at_input", "tid", "sid", "pid", "party_ivs", "pid_advances",
            "iv_frame", "button", "offset", "level", "shiny_charm", "memory_link",
            "input_frame", "target_frame")}
        expected.update(code=code, slot=slot, scene=scene, clock=launch["selection"].split()[1])
        require(launch["plan"] == expected, f"Wrong launch target: {code}/{scene}")


def export_swords(code, routes, names):
    for slot in range(18, 24):
        target = route(code, slot)
        level = 65 if slot % 2 else 45
        scene = f"static-1-4-{slot}-{target.dex}"
        key = f"{code}/{scene}"
        if key not in routes:
            continue
        row = routes[key]
        raw = row["observation"]
        image = ROOT / "assets/guides" / (key + ".png")
        observed = field_record(scene, raw, image.read_bytes())
        observed["shiny_charm"] = shiny_charm(code)
        check_battle(code, scene, slot, row, observed)
        x, z, y = target.actor[3:]
        require(row["level"] == level and raw["before"]["map"] == target.road[0]
                and player(raw["before"], code) == (0, x, z, y + 1),
                f"Wrong level, route or facing: {key}")
        data = field_battery(code, slot)
        validate(data, code)
        for base in BASES:
            require(data[base+0x19404:base+0x1940e] == data[base+0x23ba4:base+0x23bae] == HAKU
                    and struct.unpack_from("<HH", data, base+0x19414) == (row["tid"], row["sid"]),
                    f"Wrong trainer: {key}")
        save_copy(code, f"{target.dex}-{names[target.dex-1]}-Lv{level}", data)


def export():
    data = (LAB / "IREJ-run/HAKU-before-Bianca.bak").read_bytes()
    require(len(data) == 0x80000 and hashlib.sha256(data).hexdigest() == BATTERY,
            "Unexpected B2/W2 battery")
    trainer = (6633, 34444)
    for base in (0, 0x26000):
        require(data[base+0x19404:base+0x1940e] == data[base+0x23ba4:base+0x23bae]
                == "ＨＡＫＵ".encode("utf-16-le") + b"\xff\xff"
                and struct.unpack_from("<HH", data, base+0x19414) == trainer
                and data[base+0x18e04] == 0, "Expected HAKU with an empty party")
    routes = json.loads(ROUTES.read_text("utf8"), object_pairs_hook=unique_items)
    names = (ROOT / "assets/gen3/species_zh.txt").read_text("utf-8-sig").splitlines()
    for code in ("IREJ", "IRDJ"):
        for slot in range(3):
            key = f"{code}/static-1-0-{slot}-{495+slot*3}"
            row = routes[key]
            check_starter5(key, row)
            require((row["tid"], row["sid"]) == trainer, f"Wrong trainer for {key}")
        save_copy(code, "御三家-高台", data)
        sites=[(level,3,template,590 if level<=36 else 591,level) for level,template in FUNGI.items()]
        sites.extend((dex,4,dex-468,dex,65) for dex in LAKES)
        sites.extend((dex,4,room[2],dex,65) for dex,room in ROOMS.items())
        sites.append((485,4,15,485,68))
        sites.append((486,4,16,486,68))
        sites.append((488,4,17,488,68))
        chase=381 if code.startswith("IRE") else 380
        sites.append((1380,4,chase-370,chase,68))
        tower=644 if code.startswith("IRE") else 643
        sites.append((1643,4,tower-619,tower,70))
        sites.append((646,4,26,646,70))
        for key, category, template, dex, level in sites:
            scene=f"static-1-{category}-{template}-{dex}"
            row=routes.get(f"{code}/{scene}")
            if row is None:
                continue
            image=ROOT/"assets/guides"/code/(scene+".png")
            observed=relic_record(code,scene,row["observation"],image.read_bytes())[1]
            check_battle(code,scene,template,row,observed)
            if key==486:
                copy=chamber_team(code,LAB/"relic"/code)
            else:
                raw=(LAB/"relic"/code/str(key)/"room.sav").read_bytes()
                copy=in_relic_castle(code,raw,key)
            for base in BASES:
                require(struct.unpack_from("<HH",copy,base+0x19414)==(row["tid"],row["sid"]),scene)
            save_copy(code,f"{dex}-{names[dex-1]}-Lv{level}",copy)
        dex, slot = BIRDS[code[:3]][6:8]
        scene = f"static-1-3-{slot}-{dex}"
        row = routes[f"{code}/{scene}"]
        image = ROOT / "assets/guides" / code / (scene + ".png")
        require({k:v for k,v in row.items() if k != "launch"} ==
                bird_record(code, scene, row["observation"], image.read_bytes())[1],
                f"Unverified Route 4 battle: {code}")
        road = positioned(code, (LAB / "route4" / code / "road.sav").read_bytes())
        require(struct.unpack_from("<HH", road, 0x19414) == (row["tid"], row["sid"]),
                f"Wrong Route 4 trainer: {code}")
        save_copy(code, "4号道路-秃鹰娜-周四" if dex == 630 else "4号道路-勇士雄鹰-周一", road)
        export_fossils(code, routes, names)
        from nds_bw2_jelly import ferris_trade
        for key, trade in routes.items():
            if not key.startswith((code+'/static-1-7-',code+'/static-1-8-')):
                continue
            _,_,category,index,dex=key.split('/')[1].split('-')
            require('launch' in trade and trade['checkpoints']['restored']==trade['checkpoints']['before'],
                    'Unverified trade')
            raw=(LAB/'relic'/code/'1064'/'room.sav').read_bytes()
            battery=ferris_trade(code,raw,int(category),int(index))
            require(struct.unpack_from('<HH',battery,0x19414)==(trade['tid'],trade['sid']),'Wrong trainer')
            save_copy(code, ('阿铁' if category=='7' else '琉璃')+'-'+names[int(dex)-1],battery)
        export_office(code, routes, names,4,133,10)
        export_office(code, routes, names,5,585,30)
        export_office(code, routes, names,9,129,5)
        export_office(code, routes, names,8,440,1)
        slot, dex = (6,443) if code=="IREJ" else (7,147)
        export_office(code, routes, names,slot,dex,1)
        for slot,level in [(10 if code=="IREJ" else 11,40),(14,35),(15,65),(16,42),(17,60)]:
            species = {10:593,11:593,14:637,15:637,16:558,17:612}[slot]
            scene = f"static-1-3-{slot}-{species}"
            row = routes.get(f"{code}/{scene}")
            if row is None:
                continue
            image = ROOT / "assets/guides" / code / (scene+".png")
            observed = relic_record(code, scene, row["observation"], image.read_bytes())[1]
            check_battle(code, scene, slot, row, observed)
            folder = LAB / "relic" / code / str(slot)
            relic_save = (surfing(code,(folder/"surf.sav").read_bytes(),slot) if species==593
                          else in_relic_castle(code,(folder/"room.sav").read_bytes(),slot))
            require(all(struct.unpack_from("<HH", relic_save, base+0x19414) == (row["tid"], row["sid"])
                        for base in BASES), f"Wrong trainer: {code} {scene}")
            save_copy(code, f"{species}-{names[species-1]}-Lv{level}", relic_save)
        export_swords(code, routes, names)


if __name__ == "__main__":
    export()
