"""Compare CTR tracker resources with PKHeX's four original personal tables.

Read work/pk-src.tgz directly. No ROM, save, emulator or generator is used.
"""
from gzip import open as gzip_open
from pathlib import Path
from struct import unpack_from
import tarfile


ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "assets/ironmon"
# PersonalInfo6XY, PersonalInfo6AO and PersonalInfo7.
GAMES = {
    "xy": (15, 6, 0x40, 721),
    "ao": (16, 6, 0x50, 721),
    "sm": (17, 7, 0x54, 802),
    "uu": (18, 7, 0x54, 807),
}


def personal(raw, size, count):
    assert len(raw) % size == 0
    rows = [raw[pos:pos + size] for pos in range(0, len(raw), size)]
    normal = {dex: rows[dex] for dex in range(1, count + 1)}
    forms, used = {}, set()
    for dex, base in normal.items():
        start = unpack_from("<H", base, 0x1C)[0]
        assert 1 <= base[0x20] <= 32, dex
        for number in range(1, base[0x20]):
            # Cosmetic variants with no FormStatsIndex use the base record.
            index = start + number - 1 if start else dex
            if start:
                assert index > count and index not in used, (dex, number, index)
                used.add(index)
            forms[dex, number] = rows[index]
    assert used == set(range(count + 1, len(rows))), "unaccounted personal records"
    return normal, forms


def profile(row):
    # Display order puts Speed last. Include the total and both ability slots.
    hp, atk, defense, speed, spa, spd = row[:6]
    return (sum(row[:6]), row[6], row[7], row[24], row[25],
            hp, atk, defense, spa, spd, speed, row[26])


def weight(row):
    return unpack_from("<H", row, 0x26)[0]


def lines(file):
    return (DATA / file).read_text(encoding="utf-8-sig").splitlines()


def ordinary(version, generation, normal, differences):
    species = [tuple(map(int, s.split())) for s in lines(f"species{generation}.txt")]
    weights = list(map(int, lines("weights.txt")))
    base = {}
    with gzip_open(DATA / f"dex{version}.gz", "rt", encoding="utf-8-sig") as source:
        for line in source:
            if not line.startswith("P\t"):
                continue
            _, number, rate, _, stats, _, skills = line.rstrip("\r\n").split("\t")
            dex = int(number)
            assert dex in normal and dex not in base, (version, dex)
            row = normal[dex]
            first, second, hidden = row[24:27]
            # Repeated abilities are blank in dex files. In particular 109/110
            # have Levitate in all three slots through Gen VII.
            expected = [str(first), str(second) if second != first else "",
                        str(hidden) if hidden != first else ""]
            if skills.split(",") != expected:
                differences.append(f"dex{version} #{dex} abilities {skills} != {','.join(expected)}")
            if int(rate) != row[8]:
                differences.append(f"dex{version} #{dex} catch rate {rate} != {row[8]}")
            assert weights[dex - 1] == weight(row), (version, dex, "weight")
            index, *data = species[dex - 1]
            base[dex] = (*data, *map(int, stats.split()), int(skills.split(",")[2] or first))
            assert index == dex and base[dex][:-1] == profile(row)[:-1], (version, dex, base[dex], profile(row))
    assert base.keys() == normal.keys(), (version, base.keys() ^ normal.keys())
    if version in (16, 18):
        assert len(species) == len(base)
    return base


def resources(version, generation):
    hidden, forms, weights = {}, {}, {}
    for line in lines(f"variants{version}.txt"):
        key, ability, moves = line.split()
        key = int(key)
        # Low species IDs are tagged to keep variant IDs out of the base range.
        dex, number = divmod(key & 0x7FFF, 32)
        assert key == dex * 32 + number + (0x8000 if dex < 32 else 0)
        assert (dex, number) not in hidden and moves, (version, key)
        hidden[dex, number] = int(ability)
    for line in lines(f"forms/ctr{generation}.txt"):
        parts = line.split()
        assert len(parts) in (16, 17) and int(parts[0]) == generation, line
        if len(parts) == 17:
            assert 15 <= int(parts[16]) <= (16 if generation == 6 else 18), line
            if version < int(parts[16]):
                continue
        key = int(parts[4]), int(parts[1])
        assert key in hidden and key not in forms, (version, key)
        forms[key] = (*map(int, parts[5:16]), hidden[key])
        assert (DATA / f"forms/{key[0]}-{parts[3]}.png").is_file(), line
    assert forms.keys() == hidden.keys(), (version, forms.keys() ^ hidden.keys())
    for line in lines(f"formweights{generation}.txt"):
        dex, number, value = map(int, line.split())
        assert (dex, number) not in weights and value > 0, line
        weights[dex, number] = value
    return forms, weights


def check(game, raw, differences):
    version, generation, size, count = GAMES[game]
    normal, forms = personal(raw, size, count)
    base = ordinary(version, generation, normal, differences)
    entries, weights = resources(version, generation)
    # Every table contains Eternal Flower Floette. X/Y also contains the
    # two Mega forms for which the corresponding stones are unavailable.
    excluded = {(670, 5)}
    if game == "xy":
        excluded.update(((380, 1), (381, 1)))
    for key in excluded:
        assert profile(forms[key]) != base[key[0]] and key not in entries, (game, key)
    # Totem Raticate and Marowak share their Alolan form's stats and
    # abilities but need separate weights. Marowak is US/UM only.
    aliases = {}
    for dex in (20, 105):
        available = generation == 7 and (dex == 20 or game == "uu")
        assert ((dex, 2) in forms) == available, (game, dex)
        if available:
            assert profile(forms[dex, 2]) == profile(forms[dex, 1]) != base[dex]
            assert weight(forms[dex, 2]) != weight(forms[dex, 1])
            aliases[dex, 2] = dex, 1
    # Resolute Keldeo has its own learnset despite an unchanged profile.
    assert profile(forms[647, 1]) == base[647]
    required = {(647, 1)}
    changes = {}
    for key, row in forms.items():
        dex, number = key
        if weight(row) != weight(normal[dex]):
            changes[key] = weight(row)
        if key in excluded:
            continue
        if key not in aliases and profile(row) != base[dex]:
            required.add(key)
        actual = entries.get(aliases.get(key, key), base[dex])
        assert actual == profile(row), (game, key, actual, profile(row))
        assert weights.get(key, weight(normal[dex])) == weight(row), (game, key, "weight")
    assert entries.keys() == required, (game, entries.keys() ^ required)
    # The generation-wide weight file also contains later, version-gated
    # forms. Compare its exact contents using the final game in each pair.
    if game in ("ao", "uu"):
        assert weights == changes, (game, weights.items() ^ changes.items())
    print(f"{game.upper()}: {count} base, {len(forms)} declared forms, "
          f"{len(entries)} profiles, {len(aliases)} Totem aliases, {len(changes)} weight changes")


def main():
    differences = []
    with tarfile.open(ROOT / "work/pk-src.tgz") as archive:
        for game in GAMES:
            path = f"PKHeX-master/PKHeX.Core/Resources/byte/personal/personal_{game}"
            check(game, archive.extractfile(path).read(), differences)
    if differences:
        raise AssertionError("\n" + "\n".join(differences))
    print("CTR profiles and weights OK")


if __name__ == "__main__":
    main()
