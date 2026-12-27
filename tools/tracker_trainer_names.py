"""Index Gen IV opponents by pret trainer symbols. No ROMs are modified.

Inputs under work/trainer-index (Git blob IDs):
pt.txt: pret/pokeplatinum generated/trainers.txt 6b254304cb4b31203b4fbc7d6cce3998ed65bf56
classes.txt: pret/pokeplatinum generated/trainer_classes.txt c3ba5b0490c881f95e0f30cbf6f345bc0737af5a
hg.h: pret/pokeheartgold include/constants/trainers.h f39b49953d36c7c2d85b92071c89a7b3802d2481
Diamond and Pearl use pret/pokediamond include/constants.
ThirdLemon/TrainerTyrant TrainerTyrantForm/DefaultJSON:
BlackWhiteSlots.json d81d60fd38d8fc68c7c5576d1c78018cf5f61a10
DefaultSlots.json a23e96b148ef0562db080d45fee88435619424ed
"""
import gzip
import json
import re
from pathlib import Path
from tracker_trainer_locations import verified_links

base = Path("work/trainer-index")
dp = Path("work/pokediamond-master/include/constants")
assets = Path("assets/ironmon")
events = verified_links()


def location(code, trainer, detail, fallback="", translated=""):
    choices = events[code].get(trainer, set())
    if len(choices) == 1:
        en, zh = next(iter(choices))
        # Field scripts identify the section even when the text index only
        # names the entire dungeon. Keep the trainer class and replace the area.
        label = detail.partition(" · ")[0]
        return f"{label} · {en}\t{label} · {zh}\t{en}"
    return f"{detail}\t{translated or detail}\t{fallback}"


def defines(path, prefix):
    return {int(index): name for name, index in re.findall(
        r"^#define " + prefix + r"([A-Z0-9_]+)\s+(\d+)\b", path.read_text(), re.M)}


def generated(file, prefix):
    return [s.removeprefix(prefix) for s in (base / file).read_text().splitlines()]


classes = set(defines(dp / "trainer_classes.h", "TRAINER_CLASS_").values())
classes.update(generated("classes.txt", "TRAINER_CLASS_"))
classes.update("""ACE_TRAINER BREEDER CYCLIST POKEFAN PSYCHIC RANGER SCHOOL_KID SKIER SWIMMER
    TUBER BIKER BOARDER BURGLAR ELDER ELITE_FOUR EXECUTIVE FIREBREATHER JUGGLER KIMONO_GIRL
    LEADER MEDIUM MYSTERY_MAN PARTNER PKMN_TRAINER POKE_MANIAC ROCKET_BOSS SAGE SUPER_NERD
    TEACHER TEAM_ROCKET TEAM_ROCKET_F""".split())
prefixes = sorted(classes, key=len, reverse=True)


def labels(symbol):
    raw = re.sub(r"(_REMATCH)?_\d+$", "", symbol).removesuffix("_REMATCH")
    raw = raw.replace("LT_SURGE_LT__SURGE", "LT_SURGE")
    raw = re.sub(r"_([A-Z]+)_\1$", r"_\1", raw)
    full = raw.replace("_", " ").title()
    if raw.startswith("GALACTIC_GRUNT"):
        return "Galactic Grunt", full
    if raw.startswith("RIVAL_"):
        return "Rival", full
    for person in ("DAWN", "LUCAS", "BUCK", "RILEY", "CHERYL", "MARLEY", "MIRA",
                   "CYRUS", "MARS", "JUPITER", "SATURN", "VOLKNER", "FLINT"):
        if person in raw.split("_"):
            return person.title(), full
    for prefix in prefixes:
        if raw.startswith(prefix + "_"):
            raw = raw[len(prefix) + 1:]
            break
    short = raw.replace("_", " ").title().replace(" And ", " & ")
    return short, full


for code, count, table in (
    ("ADA", 849, defines(dp / "trainers.h", "TRAINER_")),
    ("CPU", 927, dict(enumerate(generated("pt.txt", "TRAINER_")))),
    ("IPK", 737, defines(base / "hg.h", "TRAINER_")),
):
    assert set(range(1, count + 1)) <= table.keys()
    ids = {int(r.split()[1]) for r in gzip.open(assets / f"rosters{code}.gz")}
    lines = []
    for trainer in sorted(ids):
        symbol = table[trainer]
        if "DUMMY" in symbol.split("_") or symbol.startswith(("UNUSED_", "NONE")):
            continue
        short, full = labels(symbol)
        assert short and not short.isdigit(), (code, trainer, symbol)
        lines.append(f"{trainer}\t{short}\t{location(code, trainer, full)}\n")
    print(code, len(lines), "of", len(ids))
    (assets / f"trainerNames{code}.gz").write_bytes(gzip.compress("".join(lines).encode(), mtime=0))


# ThirdLemon/TrainerTyrant, TrainerTyrantForm/DefaultJSON, one-based trainer IDs.
for code, filename, count in (
    ("IRB", "BlackWhiteSlots", 615), ("IRA", "BlackWhiteSlots", 615),
    ("IRE", "DefaultSlots", 813), ("IRD", "DefaultSlots", 813),
):
    slots = json.loads((base / (filename + ".json")).read_text(encoding="utf8"))["Slots"]
    assert len(slots) == count
    routes = "IRE" if code == "IRD" else code
    for row in gzip.open(assets / f"routes{routes}.gz", "rt", encoding="utf8"):
        fields = row.split("\t")
        if fields[0] == "D":
            name = fields[3] or fields[1]
            assert slots[int(fields[2])-1]["Name"] == ("Colress" if name=="Colres" else name)
    ids = {int(r.split()[1]) for r in gzip.open(assets / f"rosters{code}.gz")}
    places = {}
    for row in gzip.open(assets / f"wild{code}.gz", "rt", encoding="utf8"):
        fields = row.rstrip().split("\t")
        if fields[0] == "A":
            places.setdefault(fields[1], []).append(fields[2])
    lines = []
    located = 0
    for trainer in sorted(ids):
        slot = slots[trainer-1]
        name = slot["Name"].strip()
        if not name.strip("-"):
            continue
        label, _, place = slot["Export Name"].partition(" - ")
        if place.isdigit():
            place = ""
        if label == "Youngster Terrel":
            label = "Youngster Terrell"
        label = label.replace("Alf & Gred", "Alf & Fred").replace("Trainer Piece", "Trainer Pierce")
        local = place if len(places.get(place, [])) == 1 else ""
        located += bool(local)
        detail = label + (" · " + place if place else "")
        translated = label + " · " + places[local][0] if local else detail
        lines.append(f"{trainer}\t{name}\t{location(code, trainer, detail, local, translated)}\n")
    print(code, len(lines), "of", len(ids), "indexed locations", located)
    (assets / f"trainerNames{code}.gz").write_bytes(gzip.compress("".join(lines).encode(),mtime=0))
