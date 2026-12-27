"""Read-only comparison of Gen III-V evolution and capture data with the dex."""
from collections import defaultdict
from pathlib import Path
from struct import iter_unpack
import gzip
import sys

import ndspy.narc
import ndspy.rom

ASSETS = Path("assets/ironmon")
VERSIONS = dict(ADA=8, APA=8, CPU=9, IPK=10, IPG=10, IRB=11, IRA=11, IRE=14, IRD=14)
ITEMS = {gba: [(ASSETS / f"items{suffix}_{lang}.txt").read_text("utf8").splitlines()
               for lang in ("zh", "en")] for gba, suffix in [(True, "3"), (False, "")]}
GBA = dict(AXV=5, AXP=5, BPE=6, BPR=7, BPG=107)
NATIONAL = [0] + [int(line.split()[0]) for line in (ASSETS / "species.txt").read_text().splitlines()]


def item_key(name):
    return "".join(c for c in name.lower() if c.isalnum())


def check_rule(version, method, arg, child, zh, en):
    if version in (7, 107) and method in (2, 3):
        return "Trade to Ruby" in en
    if method in (1, 2, 3):
        return "Friendship 220" in en and "亲密度220" in zh and (
            method == 1 or ("Day" if method == 2 else "Night") in en)
    if method in (4, 9, 10, 11, 12, 13, 14, 15, 23, 24):
        extra = {9: "Atk>Def", 10: "Atk=Def", 11: "Atk<Def", 12: "0–4", 13: "5–9",
                 15: "open slot", 23: "♂", 24: "♀"}.get(method, "")
        return all(f"Lv.{arg}" in x for x in (zh, en)) and extra in en
    if method == 5:
        return en == "Trade"
    if method == 7:
        return en == "Trade for " + {589: "Shelmet", 617: "Karrablast"}[child]
    if method in (6, 8, 17, 18, 19, 20):
        prefix = {6: "Trade Hold", 17: "♂", 18: "♀", 19: "Day Hold", 20: "Night Hold"}.get(method, "")
        items = ITEMS[version < 8 or version == 107]
        return prefix in en and items[0][arg] in zh and item_key(items[1][arg]) in item_key(en)
    if method == 16:
        return f"Beauty {arg}" in en
    if method == 21:
        return en.startswith("Know " + {102:"Mimic", 205:"Rollout", 246:"Ancient Power", 458:"Double Hit"}[arg])
    if method == 22:
        return arg == 223 and "Remoraid" in en
    if version == 10:
        return "Trade to Diamond" in en
    return {25:"Mt. Coronet" if version < 11 else "Chargestone Cave",
            26:"Moss Rock", 27:"Ice Rock"}[method] in en


def verify(path):
    with path.open("rb") as stream:
        code = stream.read(16)[12:16].decode("ascii", "replace")
    version = VERSIONS.get(code[:3])
    if not version:
        return 0
    archive = "a/0/1/9" if version >= 11 else "a/0/3/4" if version == 10 else "poketool/personal/evo.narc"
    rom = ndspy.rom.NintendoDSRom.fromFile(str(path))
    rows = ndspy.narc.NARC(rom.getFileByName(archive)).files
    personal = {8:"poketool/personal_pearl/personal.narc" if code[:3] == "APA" else "poketool/personal/personal.narc",
                9:"poketool/personal/pl_personal.narc",
                10:"a/0/0/2",11:"a/0/1/6",14:"a/0/1/6"}[version]
    profiles = ndspy.narc.NARC(rom.getFileByName(personal)).files
    rates = {i: profiles[i][8] for i in range(1,650 if version>=11 else 494)}
    entries = ((parent, *record) for parent in range(1, 650 if version >= 11 else 494)
               for record in iter_unpack("<3H", rows[parent][:42]))
    return compare(code, version, entries, rates)


def verify_gba(path):
    data = path.read_bytes()
    code = data[172:176].decode("ascii", "replace")
    version = GBA.get(code[:3])
    if not version:
        return 0
    # Each species has five padded records. Locate the first two by their level and target.
    start = data.index(bytes.fromhex("040010000200") + bytes(34) + bytes.fromhex("040020000300"))
    first = data.index(bytes.fromhex("2d31312d41410c032d"))
    rates = {dex: data[first+28*i+8] for i,dex in enumerate(NATIONAL[1:412]) if dex}
    entries = ((NATIONAL[index], method, arg, NATIONAL[target]) for index in range(1, 412)
               if NATIONAL[index] for method, arg, target in iter_unpack("<3H2x", data[start+40*(index-1):start+40*index]))
    return compare(code, version, entries, rates)


def compare(code, version, entries, rates):
    rules = defaultdict(list)
    parents = {}
    with gzip.open(ASSETS / f"dex{version}.gz", "rt", encoding="utf8") as data:
        for line in data:
            kind, key, *fields = line.rstrip("\n").split("\t")
            if kind == "P":
                assert rates.pop(int(key)) == int(fields[0]), (code, key, "catch rate")
                if int(fields[1]):
                    parents[int(key)] = int(fields[1])
            elif kind == "E":
                rules[int(key)].append(fields)
    assert not rates, (code, rates.keys())
    actual = {}
    count = 0
    for parent, method, arg, child in entries:
        if not method:
            continue
        # Gen V inserted reciprocal trades at index 7.
        if (version < 11 or version == 107) and method >= 7:
            method += 1
        actual[child] = parent
        assert any(check_rule(version, method, arg, child, *r) for r in rules[child]), (
            code, parent, child, method, arg, rules[child])
        count += 1
    assert actual == parents, (code, actual.items() ^ parents.items())
    return count


if __name__ == "__main__":
    paths = [Path(x) for x in sys.argv[1:]] or Path("roms").rglob("*")
    checks = {".nds": verify, ".gba": verify_gba}
    counts = [n for path in paths if path.suffix.lower() in checks and (n := checks[path.suffix.lower()](path))]
    if not counts:
        raise SystemExit("No supported Gen III-V ROMs")
    print(f"Verified {sum(counts)} evolution records in {len(counts)} ROMs")
