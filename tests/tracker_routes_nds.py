"""Validate every packed NDS encounter group without a ROM or the PF bridge."""
import gzip
from collections import defaultdict
from pathlib import Path

assets = Path(__file__).resolve().parents[1] / "assets" / "ironmon"
groups_checked = 0
for game in "ADA APA CPU IPK IPG IRB IRA IRE IRD".split():
    groups = defaultdict(dict)
    with gzip.open(assets / f"wild{game}.gz", "rt", encoding="utf8") as stream:
        for line in stream:
            fields = line.rstrip("\n").split("\t")
            if fields[0] == "A":
                title = fields[1]
                continue
            _, area, key, dex, lo, hi, rate = fields
            method, periods, flag = key.split(":")
            if flag in ("1", "2") or (game.startswith("IP") and area == "148" and int(method) >= 7):
                assert not rate
                continue
            assert 1 <= int(rate) <= 100 and 1 <= int(lo) <= int(hi) <= 100
            for period in periods:
                group = groups[int(area), title, int(method), int(period), int(flag)]
                slot = int(dex), int(lo), int(hi)
                assert slot not in group
                group[slot] = int(rate)
    assert groups
    for key, slots in groups.items():
        assert sum(slots.values()) == 100, (game, key, slots)
        if game.startswith("IP") and 149 <= key[0] <= 160:
            assert all(rate % 10 == 0 for rate in slots.values())
    def morning(name):
        return next(data for (_, title, method, period, flag), data in groups.items()
                    if title == name and method == period == flag == 0)
    if game == "CPU":
        assert {k:v for k,v in morning("Route 202").items() if k[0] == 396} == {
            (396, 2, 2):5, (396, 4, 4):15}
    if game in ("IRB", "IRA"):
        assert morning("Route 1") == {(dex, level, level):rate for dex in (504,506)
                                      for level,rate in ((2,20),(3,10),(4,20))}
    groups_checked += len(groups)
print(f"NDS encounter rates OK: {groups_checked} groups across 9 games")
