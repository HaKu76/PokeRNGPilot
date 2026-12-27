"""Validate every packed NDS encounter group without a ROM or the PF bridge."""
import gzip
from collections import defaultdict
from pathlib import Path

assets = Path(__file__).resolve().parents[1] / "assets" / "ironmon"
groups_checked = 0
for game in "ADA APA CPU IPK IPG IRB IRA IRE IRD".split():
    groups = defaultdict(dict)
    places = {}
    with gzip.open(assets / f"wild{game}.gz", "rt", encoding="utf8") as stream:
        for line in stream:
            fields = line.rstrip("\n").split("\t")
            if fields[0] == "A":
                title = fields[1]
                places[title] = fields[2]
                continue
            _, area, key, dex, lo, hi, rate = fields
            method, periods, flag = key.split(":")
            if game.startswith("IP") and area == "148" and int(method) >= 7:
                assert not rate
                continue
            assert 1 <= float(rate) <= 100 and 1 <= int(lo) <= int(hi) <= 100
            for period in periods:
                group = groups[int(area), title, int(method), int(period), int(flag)]
                slot = int(dex), int(lo), int(hi)
                assert slot not in group
                group[slot] = float(rate)
    assert groups
    for key, slots in groups.items():
        area, name, method, period, flag = key
        expected = 100
        if flag == 2:
            assert area == 22 and method in (2, 3, 4) and {row[0] for row in slots} == {349}
            expected = 50
        elif flag == 1:
            expected = 40
            if game in ("IRA", "IRB"):
                expected = 40.1
            elif game in ("IRE", "IRD"):
                expected = 41
            elif game.startswith("IP"):
                extra = {"Route 35", "Route 38", "Route 13", "Dark Cave (Route 31)", "Mt. Mortar 1F"}
                grass = 81 if name == "Route 47" else 41 if name in extra else 40
                expected = (grass, 60, 15, 70 if name in ("Route 32", "Route 44") else 65, 100)[method]
        assert sum(slots.values()) == expected, (game, key, slots)
        if game.startswith("IP") and 149 <= key[0] <= 160:
            assert all(rate % 10 == 0 for rate in slots.values())
    swarms = {key[0] for key in groups if key[-1] == 1}
    assert len(swarms) == {"AD":29, "AP":29, "CP":22, "IP":20}.get(game[:2], 17 if game in ("IRA","IRB") else 19)
    assert sum(key[-1] == 2 for key in groups) == (9 if game in ("ADA", "APA", "CPU") else 0)
    def morning(name):
        return next(data for (_, title, method, period, flag), data in groups.items()
                    if title == name and method == period == flag == 0)
    if game == "CPU":
        assert {k:v for k,v in morning("Route 202").items() if k[0] == 396} == {
            (396, 2, 2):5, (396, 4, 4):15}
    if game in ("IRB", "IRA"):
        assert morning("Route 1") == {(dex, level, level):rate for dex in (504,506)
                                      for level,rate in ((2,20),(3,10),(4,20))}
    index = {"APA":"ADA","IPG":"IPK"}.get(game,game)
    roster_ids = {int(row.split()[1]) for row in gzip.open(assets / f"rosters{game}.gz")}
    linked = {}
    with gzip.open(assets / f"trainerNames{index}.gz", "rt", encoding="utf8") as names:
        for row in names:
            trainer, name, en, zh, place = row.rstrip("\n").split("\t")
            if not place:
                continue
            trainer = int(trainer)
            assert trainer in roster_ids and trainer not in linked and name
            assert en.endswith(" · " + place) and zh.endswith(" · " + places[place]), (game, trainer, en, zh)
            linked[trainer] = place
    if index in ("ADA", "CPU"):
        assert linked[1] == linked[2] == linked[3] == "Route 202"
    elif index == "IPK":
        assert linked[8] == linked[47] == "Route 30"
    elif index in ("IRA", "IRB"):
        assert linked[1] == linked[2] == linked[85] == "Route 2"
    else:
        assert linked[164] == "Route 20" and linked[646] == "Pinwheel Forest (Interior)"
        assert 598 not in linked and 599 not in linked
    groups_checked += len(groups)
print(f"NDS encounter rates OK: {groups_checked} groups across 9 games")
