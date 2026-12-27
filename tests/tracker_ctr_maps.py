"""Read-only audit of the eight packaged zone catalogues against the original titles.

No game launch, user save, or generated list of expected zone IDs is needed.
Run after preparing the local 3DSRNGTool and PokeAPI source checkouts.
"""
from collections import Counter
from pathlib import Path
from struct import iter_unpack, unpack_from
import csv
import gzip
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from tracker_ctr_rom import files, games, garc, lz11, read

ASSETS = ROOT / "assets/ironmon"
RNG = ROOT / "work/ref-3DSRNGTool_CHN/3DSRNGTool"
NAMES = RNG / "Resources/text"
COUNTS = {"EK": 360, "EC": 536, "BN": 295, "A2": 380}


def rows(code, kind):
    with gzip.open(ASSETS / f"{kind}{code}.gz", "rt", encoding="utf8") as stream:
        for line in stream:
            yield line.rstrip("\n").split("\t")


def encounters(code):
    pages, fixed = {}, {}
    for row in rows(code, "wild"):
        if row[0] == "A":
            _, name, _, ids, _ = row
            assert name and name not in pages, (code, name)
            pages[name] = []
            for field in map(int, filter(None, ids.split(","))):
                assert field not in fixed, (code, field)
                fixed[field] = name
        else:
            assert row[0] == "W"
            pages[name].append((row[2], *map(int, row[3:6]), int(row[6] or 0)))
    assert all(pages.values())
    return pages, fixed


def source6(code, stream, index):
    # Compare the game's flat copy with the per-field headers and make
    # sure an indoor zone is not linked to the street with the same name.
    count = COUNTS[code[:2]]
    path = "a/0/1/2" if code.startswith("EK") else "a/0/1/3"
    entries = list(garc(read(stream, index, path)))
    assert len(entries[count]) == count * 56
    for zone in range(count):
        raw = lz11(entries[zone])
        assert raw[:2] == b"ZO"
        start, stop, _, a, b = unpack_from("<5I", raw, 4)
        assert raw[start:stop] == entries[count][zone*56:zone*56+56]
        yield unpack_from("<H", raw, start + 28)[0] & 1023, raw[a:b]


def ea_records(code, stream, index, area):
    # Slot 9 of each eleven-file group is the encounter archive. Resolve
    # its flat FATB entry directly rather than calling the generator.
    offset, size = index["a/0/8/2" if code in ("BND", "A2A") else "a/0/8/3"]
    stream.seek(offset)
    header = stream.read(60)
    fat = header[4] + unpack_from("<I", header, header[4] + 4)[0]
    stream.seek(offset + fat + 12 + (area*11 + 9) * 16)
    mask, start, end, n = unpack_from("<4I", stream.read(16))
    base = unpack_from("<I", header, 16)[0]
    assert mask == 1 and start + n <= end and base + end <= size
    stream.seek(offset + base + start)
    data = stream.read(n)
    if n <= 8:
        return []
    raw = lz11(data)
    assert raw[:2] == b"EA"
    count = unpack_from("<H", raw, 2)[0]
    cuts = unpack_from(f"<{count+1}I", raw, 4)
    assert cuts[-1] <= len(raw)
    return [raw[a:b] for a, b in zip(cuts, cuts[1:]) if b > a]


def source7(code, stream, index):
    raw, worlds = garc(read(stream, index, "a/0/7/7"))
    headers = list(iter_unpack("<42H", lz11(raw)))
    ids = [i for i, in iter_unpack("<H", worlds)]
    assert len(headers) == len(ids)
    school = 53 if code.startswith("BN") else 62
    assert [r[38] for r in headers[school-7:school+1]] == [school] * 8
    by_id = {}
    for world, chunk in enumerate(garc(read(stream, index, "a/0/9/1"))):
        data = lz11(chunk)
        end = unpack_from("<I", data, 8)[0]
        start = 16 + unpack_from("<I", data, 24)[0]
        for zone, area in iter_unpack("<HH", data[start:end]):
            assert ids[zone] == world and zone not in by_id
            by_id[zone] = area
    assert len(headers) == len(by_id)
    areas = {i: ea_records(code, stream, index, i) for i in set(by_id.values())}
    for zone, header in enumerate(headers):
        yield header[14], areas[by_id[zone]]


def text(family, lang):
    return (NAMES / f"text_Location_{family}_{lang}.txt").read_text("utf-8-sig").splitlines()


def shore():
    # The shared Gen VII name list uses the later USUM label at 110.
    # The SM fishing source and the SM-only PokéAPI entry name it separately.
    source = (RNG / "Gen7/Gen7Encounter/LocationTable7.cs").read_text("utf-8-sig")
    assert "Location = 110, // Secluded Shore" in source
    with (ROOT / "work/pokeapi-data/data/v2/csv/location_names.csv").open(encoding="utf8") as stream:
        names = {lang: name for loc, lang, name, _ in csv.reader(stream) if loc == "757"}
    assert names["9"] == "Secluded Shore" and names["12"] == "乌拉乌拉后海岸"
    return names["9"], names["12"]


def title(base, place, field, sm):
    if sm and place == 110:
        return shore()
    extra = 231 if sm and 46 <= field <= 53 else place + 1
    suffix = base[0][extra:extra+1]
    append = suffix and suffix[0] and not suffix[0].startswith("[")
    return tuple(lang[place] + (" · " + lang[extra] if append else "") for lang in base)


def key(value):
    return value.casefold().replace("’", "").replace("'", "")


def slots(blocks):
    return {(mon & 2047, block[t+4], block[t+5])
            for block in blocks for t in (0, 356)
            for mon, in iter_unpack("<I", block[t+16:t+56]) if mon}


def check7(code, catalogue, source, pages):
    ultra = code.startswith("A2")
    # Check every indoor school map, not just the grass that gives encounters.
    school = 62 if ultra else 53
    for field in range(school-7, school+1):
        assert source[field][0] == (230 if ultra else 6)
        assert catalogue[field][2:] == ["Route 1 · Trainers’ School", "1号道路 · 训练家学校"] + (
            ["Route 1 · Trainers’ School"] if field == school else [])
    assert catalogue[0][4:] == ["Route 1 · Hau’oli Outskirts"]
    assert set(catalogue[3 if ultra else 1][4:]) == {"Route 1 · " + s for s in ("east", "south", "west")}
    if ultra:
        for field in (1, 5):
            assert catalogue[field][4:] == ["Route 1 · west"]
            assert slots(source[field][1]) == {r[1:4] for r in pages["Route 1 · west"] if r[0].startswith("Walking")}
    else:
        # The additional Lv.60 Kartana page must not appear in Moon.
        assert ("Route 17 · all areas" in catalogue[148][4:]) == (code == "BND")
    berry, shop, beach = (31, 222, 166) if ultra else (23, 194, 142)
    assert source[berry][0] == 44 and source[shop][0] == 150 and source[beach][0] == 110
    assert slots(source[berry][1]) == {(739, 7, 10)}
    assert catalogue[berry][4:] == ["Alola Berry Fields"]
    assert catalogue[beach][4:] == (["Ula'ula Beach"] if ultra else ["Secluded Shore"])
    assert catalogue[shop][4:] == ["Royal Avenue · abandoned site"]
    for zone in (school, berry, shop, beach):
        page, = catalogue[zone][4:]
        # USUM's two Lv.19 school events are scripted, outside the EA table.
        entries = {r[1:4] for r in pages[page] if r[0] not in ("SOS", "Static")}
        original = slots(source[zone][1])
        if zone == beach and not ultra:
            # In SM this area also contains Route 12 and its land encounters.
            assert entries <= original, (code, zone, entries - original)
        else:
            assert entries == original, (code, zone, entries ^ original)
    # Royal Avenue is a separate page. Only the abandoned site matches
    # the shop's exact level range and day/night walking probabilities.
    block, = source[shop][1]
    for t in (0, 356):
        rates = Counter()
        for percent, (dex,) in zip(block[t+6:t+16], iter_unpack("<I", block[t+16:t+56]), strict=True):
            rates[dex & 2047] += percent
        assert sum(rates.values()) == 100
        assert rates == {p[1]: p[4] for p in pages[catalogue[shop][4]] if p[0] == "Walking"}
    cave = 109 if ultra else 95
    assert catalogue[cave][4:] == ["Lush Jungle · east cave"]
    for field, direction in enumerate(("south", "west", "north"), cave-4):
        expected = {"Lush Jungle · "+s for s in ("north", "south", "west")} if ultra else {
            "Lush Jungle · "+direction, "Lush Jungle · all areas"}
        assert set(catalogue[field][4:]) == expected, (code, field)
    # The extra ranch and ruins tables are placeholders, not valid links.
    for field in ((151, 189) if ultra else (132, 165)):
        assert {x[0] for x in slots(source[field][1])} == {731}
        assert not catalogue[field][4:]


def verify(code, path):
    six = code.startswith("E")
    with path.open("rb") as stream:
        source = list((source6 if six else source7)(code, stream, files(stream)))
    catalogue = list(rows(code, "zones"))
    pages, fixed = encounters(code)
    assert len(catalogue) == len(source) == COUNTS[code[:2]]
    labels = [text("xy" if six else "sm", lang) for lang in ("en", "zh")]
    for zone, (row, (place, data)) in enumerate(zip(catalogue, source, strict=True)):
        number, loc, en, zh, *links = row
        assert number == str(zone) and loc == str(place), (code, zone, row)
        expected = tuple(lang[place] for lang in labels) if six else title(labels, place, zone, code.startswith("BN"))
        assert (en, zh) == expected, (code, zone, row, expected)
        assert en and zh and (en != zh or en == "???") and not en.startswith("[")
        assert len(links) == len(set(links)) and (data or not links), (code, zone, links)
        if zone in fixed:
            assert links == [fixed[zone]], (code, zone, links)
        for link in links:
            assert link in pages, (code, zone, link)
            if code.startswith("A2") and zone == 1:
                assert link == "Route 1 · west"
            elif link in ("Alola Berry Fields", "Royal Avenue · abandoned site") and not six:
                assert place == (44 if link.startswith("Alola") else 150)
            elif " · " in en:
                assert key(link) == key(en), (code, zone, en, link)
            else:
                assert key(link.split(" · ")[0]) == key(en), (code, zone, en, link)
    assert fixed.keys() <= set(range(len(catalogue)))
    if six:
        assert catalogue[0][2] == ("Vaniville Town" if code.startswith("EK") else "Littleroot Town")
        street, indoor = (264, 265) if code.startswith("EK") else (44, 391)
        assert len(catalogue[street]) > 4 and len(catalogue[indoor]) == 4
    else:
        check7(code, catalogue, source, pages)
    count = sum(len(row) > 4 for row in catalogue)
    print(code, len(catalogue), "zones,", count, "linked,", sum(len(row)-4 for row in catalogue), "pages")
    return [r[:4] for r in catalogue]


if __name__ == "__main__":
    sources = games()
    for left, right in (("EKJ", "EK2"), ("ECR", "ECL"), ("BND", "BNE"), ("A2A", "A2B")):
        assert verify(left, sources[left]) == verify(right, sources[right])
