"""Export Japanese HeartGold and SoulSilver batteries for manual acceptance.

Run python -B tests/nds_hg_export.py [IPKJ|IPGJ] after nds_acceptance.py.
Only the lab batteries are used. Shared choices at one location need one save.
"""
import argparse
from collections import defaultdict
import csv
import json

import nds_door
from nds_export4 import OUTPUT, ROOT, battery, publish


CODES = ("IPKJ", "IPGJ")
ELECTRODES = {12: "上", 14: "中", 16: "下"}


def filename(code):
    for path in (ROOT / "roms").rglob("*.nds"):
        with path.open("rb") as f:
            header = f.read(32)
        if len(header) == 32 and header[12:16] == code.encode() and header[30] == 0:
            return path.with_suffix(".sav").name
    raise FileNotFoundError(f"Missing {code} Rev 0")


def fixtures(code):
    routes = json.loads((ROOT / "tests/nds-routes.json").read_text("utf-8"))
    with (ROOT / "build/nds-acceptance.csv").open(encoding="utf-8-sig", newline="") as f:
        rows = [r for r in csv.reader(f) if r[1] == code and r[2] == "0"]
    verified = {k for k in routes if k.startswith(f"{code}/static-0-")}
    if len(rows) != 56 or {r[9] for r in rows} != verified:
        raise ValueError(f"Incomplete report for {code}")

    # Group only byte-identical starting points within each PF category.
    shared = defaultdict(dict)
    for row in rows:
        route = routes[row[9]]
        dex, name, category = int(row[6]), row[7], row[4]
        if dex == 245 and "burned_tower" in route:
            yield f"{category}-{name}-烧焦塔", battery(route["burned_tower"],code,0,dex)
        if dex == 101:
            for tested in (route, *route["other_electrodes"].values()):
                position = ELECTRODES[tested["electrode_z"]]
                yield f"{category}-{name}-{position}", battery(tested, code, 0, dex)
            continue
        raw = battery(route, code, 0, dex)
        if dex == 175 and raw != battery(route["repeat_offer"], code, 0, dex):
            raise ValueError(f"Different batteries for repeated offer in {code}")
        shared[category, raw][dex] = name
    for (category, raw), choices in shared.items():
        suffix = "机器前不过帧" if choices.keys() == {152, 155, 158} else "、".join(choices.values())
        yield f"{category}-{suffix}", raw

    # This HAKU save predates entry into the lab, with different TID/SID.
    version = f"{code}-0"
    door = json.loads(nds_door.DATA.read_text("utf-8"))[version]
    nds_door.verify(version, door)
    nds_door.verify(version, door["prediction"])
    yield "御三家-研究所门外过帧", battery(
        dict(log_sha256=door["sha256"], tid=47293, sid=42146), code, 0, 152)


def export(code):
    root = OUTPUT / code
    name = filename(code)
    saves = list(fixtures(code))
    expected = 47 + int(any(folder.endswith("-烧焦塔") for folder,_ in saves))
    if (len({folder for folder, _ in saves}) != expected or len(saves) != expected
            or len({raw for _, raw in saves}) != expected):
        raise ValueError(f"Unexpected battery grouping for {code}")
    for folder, raw in saves:
        publish(root / folder / name, raw)
    print(f"{code} Rev 0: 56/56 targets, {len(saves)} HAKU batteries in {root}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("code", choices=CODES, nargs="?")
    args = parser.parse_args()
    for selected in (args.code,) if args.code else CODES:
        export(selected)
