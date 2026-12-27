"""Offline Gen IV Transform and live form layout checks. Requires ndspy.

Run python -B tests/tracker_forms4.py [directory or .nds files].
"""
from pathlib import Path
from struct import pack
import sys

from tracker_field4 import OVERLAY, literal, read_overlay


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
            raise AssertionError(f"{code}: missing or ambiguous form handler {pattern}")
        return data.index(marker)

    # pokediamond ov11_02232264.s:02236926 copies bytes 0..0x27,
    # through ability, excluding HP, personality and the held item.
    # 02237970 reads the low five bits of form for base stat lookup.
    if code in ("ADAJ", "APAJ"):
        copy = unique("985c8854521c282afad3")
        form = unique("e96ec02041436a185048105a5049515cc906c90e0222")
        if literal(data, form + 8) != 0x2D40 or literal(data, form + 12) != 0x2D66:
            raise AssertionError(f"{code}: BattleMon or form offset")
    else:
        copy = unique("115c1954401c2828fad3")
        # 0xc0 stride, 0xb5 << 6 = 0x2d40, byte +0x26, LSL/LSR #27.
        form = unique("e96ec0204843b5212a188901505a2631515c0222c906c90e")
    if data.count(pack("<I", 0x2D67)) < 2:
        raise AssertionError(f"{code}: BattleMon ability offset")
    print(f"{code} rev {header[30]} Transform {battle.ramAddress+copy:08X} form {battle.ramAddress+form:08X}")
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
    count = sum(verify(path) for path in sorted(files) if path.is_file())
    if not count:
        raise SystemExit("No supported Gen IV ROMs found")
    print("Gen IV Transform and form layout verified:", count)
