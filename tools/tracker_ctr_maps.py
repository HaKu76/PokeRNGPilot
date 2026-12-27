"""Build the Gen VI/VII current-location index from installed game content."""
import gzip
from collections import defaultdict
from pathlib import Path
from struct import iter_unpack

from tracker_ctr_rom import games, files, garc, read, lz11
from tracker_ctr_location6 import zones
from tracker_ctr_location7 import area_zones, area_data, sections

OUT = Path("assets/ironmon")
TEXT = Path("work/ref-3DSRNGTool_CHN/3DSRNGTool/Resources/text")


def labels(family, language):
    return (TEXT / f"text_Location_{family}_{language}.txt").read_text("utf-8-sig").splitlines()


def key(text):
    return text.casefold().replace("’", "").replace("'", "")


def place_names(code, stream, idx):
    # Place IDs are distinct from zone IDs and from the indexes in wild*.gz.
    if code.startswith("E"):
        for place, _, wild in zones(code, stream, idx):
            yield place, bool(wild)
        return
    headers = lz11(next(garc(read(stream, idx, "a/0/7/7"))))
    active = set()
    groups = area_zones(stream, idx)
    for area, packed in enumerate(area_data(code, stream, idx, 9)):
        if len(packed) <= 8:
            continue
        tables = sections(lz11(packed), b"EA")
        if any(tables):
            active.update(groups[area])
    for field, row in enumerate(iter_unpack("<42H", headers)):
        yield row[14], field in active


def build(code, stream, idx):
    family = "xy" if code.startswith("E") else "sm"
    en, zh = (labels(family, lang) for lang in ("en", "zh"))
    pages = defaultdict(list)
    linked = {}
    with gzip.open(OUT / f"wild{code}.gz", "rt", encoding="utf8") as src:
        for line in src:
            if line.startswith("A\t"):
                _, title, _, maps, _ = line.rstrip("\n").split("\t")
                pages[key(title.split(" · ")[0])].append(title)
                for field in maps.split(","):
                    if field:
                        linked[int(field)] = title
    for field, (place, wild) in enumerate(place_names(code, stream, idx)):
        title, name = en[place], zh[place]
        assert title and name and not title.startswith("["), (code, field, place)
        # Keep previously verified floor-specific pages. Else use the
        # parent place, never infer a floor from a shared encounter table.
        choices = pages[key(title)] if wild else []
        if field in linked:
            assert linked[field] in choices, (code, field, title)
            choices = [linked[field]]
        elif family == "sm":
            original = code.startswith("BN")
            if place == 110 and original:
                title, name = "Secluded Shore", "乌拉乌拉后海岸"
                choices = pages[key("Secluded Shore")] if wild else []
            # SM's school grounds share the location label with the
            # outskirts. USUM has a separate place ID for the same area.
            if 46 <= field <= 53 and original:
                assert place == 6
                section = 231
            else:
                section = place + 1
            suffix = en[section] if section < len(en) else ""
            if suffix and not suffix.startswith("["):
                title += " · " + suffix
                name += " · " + zh[section]
                choices = [a for a in choices if key(a) == key(title)]
            elif place == 8:
                choices = [a for a in choices if a.rsplit(" · ", 1)[-1] in ("east", "south", "west")]
            elif place == 34:
                choices = [a for a in choices if a.endswith(" · inside")]
            elif place == 86:
                choices = [a for a in choices if not a.endswith(" · totems den")]
            elif place == 132:
                choices = [a for a in choices if not a.endswith(" · outer cape")]
            # Confirmed against the species, levels and percentages of the
            # original EA blocks. Area IDs alone also include placeholder data.
            if wild:
                if place == 44:
                    choices = pages[key("Alola Berry Fields")]
                elif place == 150:
                    choices = [a for a in pages[key("Royal Avenue")] if a.endswith(" · abandoned site")]
                elif not original and field in (1, 5):
                    choices = ["Route 1 · west"]
                elif place == 90:
                    if field in (95, 109):
                        choices = ["Lush Jungle · east cave"]
                    elif original:
                        part = {91: "south", 92: "west", 93: "north"}[field]
                        choices = [a for a in choices if a.endswith((" · " + part, " · all areas"))]
                    else:
                        choices = [a for a in choices if not a.endswith(" · east cave")]
                elif field in ((132, 165) if original else (151, 189)):
                    assert place in (78, 140)
                    choices = []
        assert all("\t" not in x and "\n" not in x for x in (title, name, *choices))
        yield "\t".join([str(field), str(place), title, name, *choices])


if __name__ == "__main__":
    for code, path in games().items():
        with path.open("rb") as content:
            lines = list(build(code, content, files(content)))
        assert len(lines) == {"EK": 360, "EC": 536, "BN": 295, "A2": 380}[code[:2]]
        (OUT / f"zones{code}.gz").write_bytes(gzip.compress(("\n".join(lines)+"\n").encode(), mtime=0))
        print(code, len(lines), "zones,", sum(row.count("\t") > 3 for row in lines), "with encounter pages")
