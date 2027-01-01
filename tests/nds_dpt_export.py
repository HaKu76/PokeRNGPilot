"""Export Japanese Diamond, Pearl and Platinum acceptance batteries without replacing saves."""
import argparse
import json

from nds_export4 import OUTPUT, ROOT, battery, publish


# ROM revision, PF targets, distinct starting saves including first Spear Pillar visits.
VERSIONS = {"ADAJ": (0, 26, 24), "APAJ": (6, 26, 24), "CPUJ": (0, 37, 32)}


def filename(code, rev):
    matches = []
    for path in (ROOT / "roms").rglob("*.nds"):
        with path.open("rb") as rom:
            header = rom.read(32)
        if len(header) == 32 and header[12:16] == code.encode("ascii") and header[30] == rev:
            matches.append(path.with_suffix(".sav").name)
    if len(matches) != 1:
        raise ValueError(f"Expected one {code} Rev {rev} ROM, found {len(matches)}")
    return matches[0]


def labels(names, category, template, dex, route):
    label = f"{dex}-{names[dex-1]}"
    if category == 0:
        label = "御三家"
    elif category == 7 and dex in (144, 145, 146):
        label = "144-146-" + "、".join(names[143:146])
    elif dex == 487:
        label += "-起源形态" if template == 15 else "-归途洞窟"
    elif "first_pillar" in route:
        yield label + "-首次剧情", route["first_pillar"]
        label += "-再次触发"
    yield label, route


def export(code):
    rev, total, expected = VERSIONS[code]
    name = filename(code, rev)
    routes = json.loads((ROOT / "tests/nds-routes.json").read_text("utf-8"))
    names = (ROOT / "assets/gen3/species_zh.txt").read_text("utf-8-sig").splitlines()
    prefix = f"{code}/static-{rev}-"
    rows = {key: route for key, route in routes.items() if key.startswith(prefix)}
    saves = {}
    for key, route in rows.items():
        category, template, dex = map(int, key[len(prefix):].split("-"))
        for label, sample in labels(names, category, template, dex, route):
            data = battery(sample, code, rev, dex)
            # The three starters, both Manaphy templates and Oak's birds share starts.
            if saves.setdefault(label, data) != data:
                raise ValueError(f"Conflicting batteries for {code} {label}")
    if len(rows) != total or len(saves) != expected or len(set(saves.values())) != expected:
        raise ValueError(f"Unexpected {code} coverage: {len(rows)} targets, {len(saves)} saves")
    for label, data in saves.items():
        publish(OUTPUT / code / label / name, data)
    print(f"{code} Rev {rev}: {len(rows)} targets, {len(saves)} batteries, {name}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("code", choices=VERSIONS)
    export(parser.parse_args().code)
