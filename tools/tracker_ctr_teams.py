"""Build per-version trainer catalogues from installed Gen VI/VII games.

Each TSV line stores trainer ID, class ID, comma-separated field IDs,
reserved area title, known name, category and roster. Each roster member
stores species, level, held item, form and all four move slots. Preserve
zeroes: a default moveset is distinct from an explicit partial moveset.
"""
from pathlib import Path
from struct import unpack_from
import gzip

from tracker_ctr_location6 import locations as locations6
from tracker_ctr_location7 import locations as locations7
from tracker_ctr_rom import files, games, garc, read

ASSETS = Path(__file__).resolve().parents[1] / "assets/ironmon"
TABLES = {
    "XY": ("a/0/3/8", "a/0/4/0", 784, 1572),
    "AO": ("a/0/3/6", "a/0/3/8", 949, 1868),
    "SM": ("a/1/0/5", "a/1/0/6", 484, 853),
    "UU": ("a/1/0/6", "a/1/0/7", 652, 1139),
}
FAMILY = {c: g for g, codes in zip(TABLES, ("EKJ EK2", "ECR ECL", "BND BNE", "A2A A2B"))
          for c in codes.split()}

# Citra-Tracker-v2 util/logreader.py trainerlist uses zero-based row
# indices. Keep the one-based trainer numbers: a class ID can be reused by
# unrelated teams. In ORAS the first 14 names need Wally at the end, not
# the start: #561 leads with Geodude and #583 ends with Gallade.
LEADERS = {
    "XY": {
        "Gym Leaders": {6: "Viola", 76: "Grant", 21: "Korrina", 22: "Ramos",
                        23: "Clemont", 24: "Valerie", 25: "Olympia", 26: "Wulfric"},
        "Elite Four": {187: "Wikstrom", 269: "Malva", 270: "Drasna", 271: "Siebold"},
        "Champion": {276: "Diantha"},
        "Team Flare": {303: "Lysandre", 525: "Lysandre", 526: "Lysandre"},
    },
    "AO": {
        "Rivals": {583: "Wally"},
        "Gym Leaders": {561: "Roxanne", 563: "Brawly", 567: "Wattson", 569: "Flannery",
                        570: "Norman", 571: "Winona", 552: "Tate & Liza", 572: "Wallace"},
        "Elite Four": {553: "Sidney", 554: "Phoebe", 555: "Glacia", 556: "Drake"},
        "Champion": {557: "Steven"},
        "Magma/Aqua": {231: "Archie", 178: "Archie", 236: "Maxie", 235: "Maxie"},
    },
    "SM": {
        "Kahunas": {23: "Hala", 90: "Olivia", 154: "Nanu", 155: "Hapu"},
        "Elite Four": {152: "Hala", 153: "Olivia", 149: "Acerola", 156: "Kahili"},
        "Champion": {129: "Kukui", 413: "Kukui", 414: "Kukui"},
        "Skull/Aether": {138: "Guzma", 235: "Guzma", 236: "Guzma", 131: "Lusamine", 158: "Lusamine"},
    },
    "UU": {
        "Kahunas": {23: "Hala", 90: "Olivia", 154: "Nanu", 508: "Nanu", 497: "Hapu"},
        "Elite Four": {489: "Molayne", 153: "Olivia", 149: "Acerola", 156: "Kahili"},
        "Champion": {494: "Hau", 495: "Hau", 496: "Hau"},
        "Skull/Aether": {138: "Guzma", 235: "Guzma", 236: "Guzma", 131: "Lusamine"},
    },
}


def decode(family, data, party):
    if family in ("XY", "AO"):
        count = data[7 if family == "AO" else 3]
        role = unpack_from("<H", data, 2)[0] if family == "AO" else data[1]
        assert data[0] <= 3
        moves, item = bool(data[0] & 1), bool(data[0] & 2)
        stride = 8 + 2*item + 8*moves
    else:
        role, count = data[0], data[3]
        assert data[1] == 0
        stride = 32
    assert 1 <= count <= 6 and len(party) == count * stride
    team = []
    for offset in range(0, len(party), stride):
        if stride == 32:
            level, dex, form, held = unpack_from("<4H", party, offset + 14)
            attacks = unpack_from("<4H", party, offset + 24)
        else:
            level, dex, form = unpack_from("<3H", party, offset + 2)
            held = unpack_from("<H", party, offset + 8)[0] if item else 0
            attacks = unpack_from("<4H", party, offset + stride - 8) if moves else (0, 0, 0, 0)
        assert 0 < level <= 100 and 0 < dex <= 807 and form < 32
        team.append((dex, level, held, form, *attacks))
    return role, team


def export(code, path):
    family = FAMILY[code]
    meta, parties, expected, slots = TABLES[family]
    with path.open("rb") as stream:
        index = files(stream)
        rows = list(garc(read(stream, index, meta)))
        raw = list(garc(read(stream, index, parties)))
        maps = (locations6 if family in ("XY", "AO") else locations7)(code, stream, index)
    assert len(rows) == len(raw) == expected + 1
    assert not any(rows[0]) and not any(raw[0])
    assert maps.keys() <= set(range(1, len(rows)))
    known = {n: (name, category) for category, entries in LEADERS[family].items()
             for n, name in entries.items()}
    output = []
    total = 0
    for n in range(1, len(rows)):
        role, team = decode(family, rows[n], raw[n])
        total += len(team)
        name, group = known.get(n, ("", ""))
        zones = ",".join(map(str, sorted(maps.get(n, ()))))
        members = "|".join(" ".join(map(str, mon)) for mon in team)
        output.append("\t".join((str(n), str(role), zones, "", name, group, members)) + "\n")
    assert total == slots
    return "".join(output).encode("utf8")


if __name__ == "__main__":
    sources = games()
    for code in FAMILY:
        payload = export(code, sources[code])
        (ASSETS / f"trainers{code}.gz").write_bytes(gzip.compress(payload, mtime=0))
        print(code, len(payload.splitlines()), "trainer records")
