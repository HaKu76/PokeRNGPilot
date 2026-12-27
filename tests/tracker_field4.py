"""Read-only Gen IV weather and field countdown checks for local .nds files.

Run python tests/tracker_field4.py [directory or files] with ndspy.
TrackerField4.cs exercises the corresponding reader and panel transitions.
"""
from pathlib import Path
from struct import pack, unpack_from
import sys

from ndspy.code import loadOverlayTable


OVERLAY = {b"ADA": 11, b"APA": 11, b"CPU": 16, b"IPK": 12, b"IPG": 12}


def read_overlay(stream, header, overlay):
    # Only read the overlay descriptor, the matching FAT entry and battle code.
    fat, fat_size, table, size = unpack_from("<4I", header, 0x48)
    length = Path(stream.name).stat().st_size

    def read(offset, count):
        if count < 1 or offset + count > length:
            raise ValueError(f"Invalid ROM range at {offset:#x}")
        stream.seek(offset)
        return stream.read(count)

    def read_file(_, index):
        if 8 * (index + 1) > fat_size:
            raise ValueError("Overlay file outside FAT")
        start, end = unpack_from("<II", read(fat + 8 * index, 8))
        return read(start, end - start)

    return loadOverlayTable(read(table, size), read_file, [overlay])[overlay]


def literal(data, pos):
    # Thumb LDR Rd, [PC, #imm]. Japanese DP uses a literal pool rather than
    # building fieldCondition (0x180) as 6 << 6 and adding 4 for weatherTurns.
    opcode = unpack_from("<H", data, pos)[0]
    if opcode >> 11 != 9:
        raise AssertionError(f"Expected LDR at {pos:#x}")
    return unpack_from("<I", data, ((pos + 4) & ~3) + 4 * (opcode & 255))[0]


def verify(path):
    with path.open("rb") as rom:
        header = rom.read(0x58)
        overlay = OVERLAY.get(header[12:15])
        if overlay is None:
            return False
        battle = read_overlay(rom, header, overlay)
    data = battle.data
    code = header[12:16].decode("ascii")

    def unique(pattern):
        marker = bytes.fromhex(pattern)
        if data.count(marker) != 1:
            raise AssertionError(f"{code}: expected one battle signature {pattern}")
        return data.index(marker)

    def check(ok, name):
        if not ok:
            raise AssertionError(f"{code} rev {header[30]} overlay {overlay}: {name}")

    # DP ov11_0223D1DC.s, 0223E3A0..0223E65E and 0223F2C4.
    # The four weather handlers check their two-bit mask, branch separately
    # for permanent weather, and decrement the same word for temporary weather.
    check(data.count(pack("<I", 0x2D58)) >= 2, "battleMons[0].statBoosts")
    if code in ("ADAJ", "APAJ"):
        start = unique("2258111c0320014000293cd002200240002a") - 2
        for i in range(4):
            pos = start + i * 0x90
            check(literal(data, pos) == 0x180, "fieldCondition")
            check(data[pos + 6] == 3 << (2 * i) and data[pos + 14] == 2 << (2 * i), "weather flags")
            check(literal(data, pos + 58) == literal(data, pos + 64) == 0x184, "weatherTurns")
            check(data[pos + 60:pos + 64] == bytes.fromhex("2058411e"), "weather countdown")
            check(data[pos + 78] == 0xEA + i, "expiry script")
        check(literal(data, start + 0x240) == 0x180 and literal(data, start + 0x244) == 0x8000, "fog")
        gravity = start + 0x27E
        check(literal(data, gravity) == 0x180 and literal(data, gravity + 4) == 0x7000 and
              literal(data, gravity + 16) == 0x1000, "gravity")
        room = unique("29180b68244a181c1040002811d0") - 2
        check(literal(data, room) == 0x180 and literal(data, room + 6) == 0x70000 and
              literal(data, room + 16) == 0x10000, "trick room")
    else:
        start = unique("06208001215803220a423dd002221142")
        unique("0620800121580c220a423dd008221142")
        unique("06208001215830220a423fd020221142")
        unique("062080012258c021101c08423fd080201042")
        for i, delta in enumerate((0x36, 0xC6, 0x158, 0x1EC)):
            pos = start + delta
            pattern = "011d61584a1e011d6250001d20580028" if i < 3 else "081cc4302058421e081cc430c431225060580028"
            check(data.startswith(bytes.fromhex(pattern), pos), "weather countdown")
            check(data[pos + len(pattern) // 2 + 6] == 0xEA + i, "expiry script")
        unique("062080012158022080030842")  # fog
        unique("06218901635807221203181c104210d001200003181a6050")  # gravity
        unique("06218901635807221204181c104211d001200004181a6050")  # trick room
    print(f"{code} rev {header[30]} overlay {overlay} field updates {battle.ramAddress + start:08X}")
    return True


if __name__ == "__main__":
    roots = [Path(arg) for arg in sys.argv[1:]] or [Path(__file__).resolve().parents[1] / "roms"]
    files = set()
    for root in roots:
        if root.is_dir():
            files.update(root.rglob("*.nds"))
        elif root.is_file() and root.suffix.lower() == ".nds":
            files.add(root)
        else:
            raise SystemExit(f"Expected a ROM directory or .nds file: {root}")
    checked = sum(verify(path) for path in sorted(files) if path.is_file())
    if not checked:
        raise SystemExit("No supported local Gen IV ROMs found")
    print("Gen IV field and weather updates verified:", checked)
