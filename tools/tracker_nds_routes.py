"""Export NDS encounter ranges using the same PF bridge as Encounter Lookup."""
import ctypes
import gzip
from pathlib import Path

root = Path(__file__).resolve().parents[1]
tables = root / "work/pf-latest/Core/Resources/EncounterTables"
library = ctypes.CDLL(str(root / "dist/pilot_pf3.dll"))
# PF can replace slots even on maps that never receive a radio announcement.
# https://bulbapedia.bulbagarden.net/wiki/Mass_outbreak
johto_swarms = {
    1: 261, 3: (343, 316), 9: (302, 303), 12: 369, 13: 113, 19: 366,
    25: 427, 27: 370, 32: 211, 34: 280, 35: 193, 38: 209, 44: 223,
    45: 333, 47: 132,
}
hgss_targets = {f"Route {road}": mon for road, mon in johto_swarms.items()}
hgss_targets.update({"Dark Cave (Route 31)": 206, "Mt. Mortar 1F": 183,
                     "Vermilion City": 278, "Violet City": 340, "Viridian Forest": 401})
# pret/pokeplatinum src/overlay006/swarm.c
pt_maps = {f"Route {n}" for n in (201, 202, 203, 206, 207, 208, 209, 214, 215, 217,
                                  218, 221, 222, 224, 225, 226, 227, 228, 229, 230)}
pt_maps.update({"Valley Windworks", "Eterna Forest"})

# PF Core/Util/EncounterSlot.cpp, jSlot, kSlot and bwSlot without Lucky Power.
grass = (20,20,10,10,10,10,5,5,4,4,1,1)
surf = (60,30,5,4,1)
fish = (40,40,15,4,1)
johto_rod = (40,30,15,10,5)
headbutt = (50,15,15,10,5,5)
contest = (20,20,10,10,10,10,5,5,5,5)
weights4 = (grass,surf,surf,fish,fish)
weights_hgss = (grass,surf,johto_rod,johto_rod,johto_rod,(80,20),contest,headbutt,headbutt,headbutt)
weights5 = (grass,grass,grass,surf,surf,fish,fish)

for version, code in enumerate("ADA APA CPU IPK IPG IRB IRA IRE IRD".split()):
    game = ("dp", "dp", "pt", "hgss", "hgss", "bw", "bw", "bw2", "bw2")[version]
    gen = 4 if version < 5 else 5
    title = "dppt" if version < 3 else game
    def names(lang):
        lines = (root / f"assets/gen3/{title}_{lang}.txt").read_text(encoding="utf-8-sig").splitlines()
        return {int(k): v for k, v in (line.split(",", 1) for line in lines if "," in line)}
    en, zh = names("en"), names("zh")
    raw = (tables / f"Gen{gen}" / game / "mapheaders.bin").read_bytes()
    stride, offset, width = (24, 0, 1) if game == "hgss" else (24, 14, 2) if gen == 4 else (48, 20, 1 if game == "bw2" else 2)
    headers = {}
    for i in range(len(raw) // stride):
        start = i * stride + offset
        area = int.from_bytes(raw[start:start+width], "little")
        if area != (1 << (8 * width)) - 1:
            headers.setdefault(area, []).append(str(i))
    result = {}
    q = (ctypes.c_uint * 47)()
    q[0], q[1] = version, 1
    for method in range(7 if gen == 5 else 10 if game == "hgss" else 5):
        weights = (weights5 if gen==5 else weights_hgss if game=="hgss" else weights4)[method]
        flags = [0]
        if method == 0 or (game == "hgss" and method in range(1, 5)):
            flags.append(1)  # Swarm
        if version < 3 and method in range(2, 5):
            flags.append(2)  # Feebas tile
        if game == "hgss" and method == 6:
            flags.append(4)  # Before obtaining the National Dex
        baseline = {}
        for flag in flags:
            for period in range(4 if gen == 5 else 3):
                q[2], q[11], q[13] = method, period, flag
                slots = (ctypes.c_uint * (512 * 14))()
                count = library.dsChoices(q, 47, slots, 512)
                assert 0 <= count <= 512
                for i in range(count):
                    area = slots[14 * i]
                    # WildGenerator4 uses ten equally likely Safari slots. At
                    # the gate, headbutt supplies six entries despite PF's
                    # safariZone() check, so leave those probabilities unknown.
                    safari = game == "hgss" and 148 <= area <= 160
                    slot_rates = (10,) * 10 if safari else weights
                    raw_slots = slots[14*i+1:14*i+14]
                    if flag == 0:
                        baseline[period, area] = raw_slots
                    elif flag in (1, 2):
                        # Only report the replaced slots, not every ordinary species.
                        raw_slots = [v for v, old in zip(raw_slots, baseline[period, area]) if v != old]
                    # Special replacements are only a subset of the roll. Do not
                    # renormalize them or assign the first slots' probabilities.
                    distribution = {}
                    ranges = {}
                    for index, slot in enumerate(raw_slots):
                        dex, low, high = slot & 65535, slot >> 16 & 255, slot >> 24
                        if not dex or not high:
                            continue
                        assert dex <= (493 if gen == 4 else 649) and 0 < low <= high <= 100
                        if flag in (0, 4) and not (safari and area == 148 and method >= 7):
                            key = dex, low, high
                            distribution[key] = distribution.get(key, 0) + slot_rates[index]
                        lo, hi = ranges.get(dex, (low, high))
                        ranges[dex] = min(lo, low), max(hi, high)
                    if flag == 1 and game == "pt" and en[area] not in pt_maps:
                        continue
                    if flag == 1 and game == "hgss":
                        target = hgss_targets.get(en[area])
                        if isinstance(target, tuple):
                            target = target[version - 3]
                        if target not in ranges:
                            continue
                        ranges = {target: ranges[target]}
                    if ranges:
                        if distribution:
                            assert sum(distribution.values()) == 100, (code, area, method, distribution)
                            rows = tuple(sorted((*key, rate) for key, rate in distribution.items()))
                        else:
                            rows = tuple(sorted((dex, lo, hi, "") for dex,(lo,hi) in ranges.items()))
                        key = flag, method, rows
                        result.setdefault(area, {}).setdefault(key, []).append(str(period))
    if game == "hgss":
        assert all(i in result for i in range(142, 146)), "Rebuild pilot_pf3 with contest support"
    lines = []
    for area, groups in sorted(result.items()):
        if area not in en:
            print("missing", code, area)
            continue
        lines.append(("A", en[area], zh.get(area, en[area]), ",".join(headers.get(area, []))))
        for (flag, method, ranges), periods in sorted(groups.items(), key=lambda item: item[0][:2]):
            for dex, low, high, rate in ranges:
                lines.append(("W", area, f"{method}:" + "".join(periods) + f":{flag}", dex, low, high, rate))
    text = "".join("\t".join(map(str, line))+"\n" for line in lines)
    (root / f"assets/ironmon/wild{code}.gz").write_bytes(gzip.compress(text.encode(), mtime=0))
    print(code, len(result), len(lines))
