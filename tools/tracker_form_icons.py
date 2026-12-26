"""Build the NDS appearance index from the local ndstracker and PF translations.

The old portrait index already includes most alternate HGSS sheets. Keep those
in place, and store only the missing art here. Do not add cosmetic appearances
to the learnset, ability, coverage, or species tables.
"""
from pathlib import Path
import argparse
import re
import struct

tracker = Path("work/ndstracker/ironmon_tracker")
images = tracker / "images/pokemonIconSets"
forms = Path("assets/ironmon/forms")
pf = Path("work/ref-PokeFinder_CHN/Core/Resources/i18n")
styles = ("defaultIconSet", "stadiumSet", "mysteryDungeonSet", "updatedSet")
female = {521, 592, 593}


def names(language):
    rows = (pf / language / f"forms_{language}.txt").read_text(encoding="utf-8-sig")
    return {(int(dex), int(form)): name for dex, form, name in
            (line.split(",", 2) for line in rows.splitlines() if line)}


def build():
    zh, en = names("zh"), names("en")
    stats = {(int(row[4]), int(row[1])) for line in (forms / "nds.txt").read_text(encoding="utf8").splitlines()
             if (row := line.split())}
    labels, entries = [], {}
    config = (tracker / "GameConfigurator.lua").read_text(encoding="utf8")
    order = re.findall(r'"([^"]+)"', config.split("ALTERNATE_FORM_ORDER_GEN5 = {")[1].split("}")[0])
    data = (tracker / "constants/PokemonData.lua").read_text(encoding="utf8").split("PokemonData.ALTERNATE_FORMS = {")[1]
    tables = dict(re.findall(r'^    \["([^"]+)"\] = \{(.*?)\n    \}', data, re.M | re.S))
    assert len(order) == len(tables) == 23
    for base in order:
        block = tables[base]
        dex = int(re.search(r"baseIndex = (\d+)", block)[1])
        count = len(re.findall(r'\bname = "', block))
        assert count > 0
        kind = "gender" if dex in female else "stats" if (dex, 1) in stats else "appearance"
        for form in range(count + 1):
            pair = dex, form
            if kind == "gender":
                cn = english = ("♂", "♀")[form]
            else:
                english = en[pair]
                cn = zh.get(pair) or english
            labels.append(f"{dex}|{form}|{kind}|{cn}|{english}\n")
            if form == 0:
                continue
            if kind == "stats":
                stats.remove(pair)
            key = dex * 32 + form
            for style, directory in enumerate(styles, 1):
                folder = "Unfezant F" if dex == 521 and style == 1 else base
                entries[400000 + 30000 * style + key] = images / directory / "alternateForms" / folder / f"{form}.png"
            # Existing stat forms are already in portraits.bin. In the gender
            # group the shiny female sheet uses "sf" instead of "s_1".
            if kind != "stats":
                for shiny in (False, True):
                    suffix = "sf" if shiny and dex in female else ("s" if shiny else "") + f"_{form}"
                    path = images / "hgsssprites" / f"{dex}{suffix}.png"
                    if path.exists():
                        w, h = struct.unpack(">II", path.read_bytes()[16:24])
                        assert w == h and w % 4 == 0
                        entries[400000 + 30000 * (6 if shiny else 5) + key] = path
    assert not stats, stats
    header = bytearray(struct.pack("<i", len(entries)))
    payload = bytearray()
    for key, path in sorted(entries.items()):
        image = path.read_bytes()
        assert image.startswith(b"\x89PNG\r\n\x1a\n"), path
        header += struct.pack("<iii", key, 4 + 12 * len(entries) + len(payload), len(image))
        payload += image
    print(f"{len(labels)} NDS form labels, {len(entries)} alternate portraits")
    return {"nds-labels.txt": "".join(labels).encode(), "nds-icons.bin": header + payload}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    for name, content in build().items():
        target = forms / name
        if args.check:
            assert target.read_bytes() == content, target
        else:
            target.write_bytes(content)
