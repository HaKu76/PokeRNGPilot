"""Export NDS encounter ranges using the same PF bridge as Encounter Lookup."""
import ctypes
import gzip
from pathlib import Path

root = Path(__file__).resolve().parents[1]
tables = root / "work/pf-latest/Core/Resources/EncounterTables"
library = ctypes.CDLL(str(root / "dist/pilot_pf3.dll"))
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
    for method in range(7 if gen == 5 else 6 if game == "hgss" else 5):
        for period in range(4 if gen == 5 else 3):
            q[2], q[11] = method, period
            slots = (ctypes.c_uint * (512 * 14))()
            count = library.dsChoices(q, 47, slots, 512)
            assert 0 <= count <= 512
            for i in range(count):
                area = slots[14 * i]
                ranges = {}
                for slot in slots[14*i+1:14*i+14]:
                    dex, low, high = slot & 65535, slot >> 16 & 255, slot >> 24
                    if not dex or not high:
                        continue
                    assert dex <= (493 if gen == 4 else 649) and 0 < low <= high <= 100
                    lo, hi = ranges.get(dex, (low, high))
                    ranges[dex] = min(lo, low), max(hi, high)
                if ranges:
                    key = method, tuple(sorted(ranges.items()))
                    result.setdefault(area, {}).setdefault(key, []).append(str(period))
    lines = []
    for area, groups in sorted(result.items()):
        if area not in en:
            print("missing", code, area)
            continue
        lines.append(("A", en[area], zh.get(area, en[area]), ",".join(headers.get(area, []))))
        for (method, ranges), periods in groups.items():
            for dex, (low, high) in ranges:
                lines.append(("W", 0, str(method)+":"+ "".join(periods), dex, low, high, ""))
    text = "".join("\t".join(map(str, line))+"\n" for line in lines)
    (root / f"assets/ironmon/wild{code}.gz").write_bytes(gzip.compress(text.encode(), mtime=0))
    print(code, len(result), len(lines))
