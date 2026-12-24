"""Compare Gen VI/VII dex exports with PKHeX EvolutionSet and personal data.

Place Resources/byte/evolve/evos_{g6,uu}.pkl and personal_{ao,uu} in work/.
These are external data files, not Python pickles.
"""
from pathlib import Path
from struct import unpack_from, iter_unpack
import gzip
import sys

ROOT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("work")


# Check both languages on the same branch. Level and item matches alone
# cannot distinguish paired species, forms or time-of-day requirements.
CONDITIONS = {
    1: ("亲密度220", "Friendship 220"), 2: ("白天", "Day"), 3: ("夜晚", "Night"),
    5: ("通信交换", "Trade"), 6: ("通信交换", "Trade"),
    9: ("攻击>防御", "Atk>Def"), 10: ("攻击=防御", "Atk=Def"), 11: ("攻击<防御", "Atk<Def"),
    12: ("EC 高 16 位的十进制尾数为 0–4", "upper 16 bits of EC: 0–4"),
    13: ("EC 高 16 位的十进制尾数为 5–9", "upper 16 bits of EC: 5–9"),
    15: ("空位，包中备精灵球", "open slot and a Poké Ball"), 16: ("美丽度170", "Beauty 170"),
    17: ("♂", "♂"), 18: ("♀", "♀"), 19: ("白天", "Day"), 20: ("夜晚", "Night"),
    21: ("学会", "Know "), 22: ("同行铁炮鱼", "Party Remoraid"),
    23: ("♂", "♂"), 24: ("♀", "♀"),
    26: ("青苔岩石", "Moss Rock"), 27: ("冰之岩石", "Ice Rock"),
    28: ("倒置主机", "Upside down"), 29: ("妖精 友好度2", "Fairy Affection 2"),
    30: ("同行属性恶", "Party type Dark"), 31: ("下雨", "Rain"),
    32: ("白天", "Day"), 33: ("夜晚", "Night"),
}


def verify(version):
    gen6 = version < 17
    tag, personal, size, count = ("g6", "ao", 80, 721) if gen6 else ("uu", "uu", 84, 807)
    raw = (ROOT / f"evos_{tag}.pkl").read_bytes()
    data = (ROOT / f"personal_{personal}").read_bytes()
    assert raw[:2] == tag.encode()
    length = unpack_from("<H", raw, 2)[0]
    offsets = unpack_from(f"<{length+1}H", raw, 4)
    assert offsets[0] == 6 + 2 * length and offsets[-1] == len(raw)
    species = dict(enumerate(range(count + 1)))
    for dex in range(1, count + 1):
        first = unpack_from("<H", data, dex * size + 28)[0]
        if first:
            for index in range(first, first + data[dex * size + 32] - 1):
                species[index] = dex
    parents, rules = {}, {}
    with gzip.open(f"assets/ironmon/dex{version}.gz", "rt", encoding="utf8") as stream:
        for line in stream:
            kind, key, *fields = line.rstrip("\n").split("\t")
            if kind == "P" and int(fields[1]):
                parents[int(key)] = int(fields[1])
            if kind == "E":
                rules.setdefault(int(key), []).append(fields)
    items = [Path(f"assets/ironmon/items_{lang}.txt").read_text("utf8").splitlines() for lang in ("zh", "en")]
    actual = {}
    records = 0
    for index, (start, end) in enumerate(zip(offsets, offsets[1:])):
        for method, arg, child, form, level in iter_unpack("<BxHHBB", raw[start:end]):
            if version == 17 and (child > 802 or method in (40, 41, 42)):
                continue
            parent = species[index]
            assert parents.get(child) == parent, (version, parent, child)
            actual[child] = parent
            records += 1
            # Base Sandshrew and Meowth have separate runtime rules.
            if not gen6 and child in (28, 53) and index == parent:
                assert level == {28:22, 53:28}[child]
                continue
            # Trade records may retain a sibling's level byte.
            if level and method not in (5, 6, 7):
                assert any(all(f"Lv.{level}" in label for label in pair) for pair in rules[child]), (version, child, level)
            if method in (6, 8, 17, 18, 19, 20, 42) and not (not gen6 and child == 38 and index == parent):
                for col, names in enumerate(items):
                    item = names[arg]
                    assert any(item in pair[col] for pair in rules[child]), (version, child, item, rules[child])
            if method == 7:
                expected = {589: ("小嘴蜗", "Shelmet"), 617: ("盖盖虫", "Karrablast")}[child]
            elif child == 745:
                assert parent == 744 and (index != parent) == (method == 40)
                assert form == {37: 0, 38: 1, 40: 2}[method]
                zh, en = rules[child][form]
                expected = [("白天", "daytime"), ("夜晚", "night"), ("我行我素", "Own Tempo")][form]
                assert expected[0] in zh and expected[1] in en, (version, form, zh, en)
                if form == 2:
                    assert all("17:00–17:59" in name for name in (zh, en))
                continue
            elif child == 678:
                # Both sexes evolve, only the form changes.
                assert method in (23, 34) and form == int(method == 34)
                continue
            else:
                expected = CONDITIONS.get(method)
            if expected:
                assert any(expected[0] in zh and expected[1] in en for zh, en in rules[child]), (
                    version, method, child, expected, rules[child])
    assert set(rules) == set(parents)
    assert all(len(entries) == len(set(map(tuple, entries))) for entries in rules.values())
    if not gen6:
        assert len(rules[745]) == (2 if version == 17 else 3)
    assert parents == actual, (version, parents.items() ^ actual.items())
    print(version, records, "records,", len(actual), "evolutions")


if __name__ == "__main__":
    for group in range(15, 19):
        verify(group)
