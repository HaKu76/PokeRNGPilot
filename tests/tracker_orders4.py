"""Read-only Gen IV BattleContext layout checks on local ROM overlays."""
from pathlib import Path
from struct import pack, unpack_from
import re
import sys

import ndspy.rom


def verify(path):
    with path.open("rb") as stream:
        game = stream.read(16)[12:15]
    overlay = {b"ADA": 11, b"APA": 11, b"CPU": 16, b"IPK": 12, b"IPG": 12}.get(game)
    if overlay is None:
        return 0
    rom = ndspy.rom.NintendoDSRom.fromFile(str(path))
    data = rom.loadArm9Overlays([overlay])[overlay].data
    # BattleContext.battleMons[0].statBoosts. Order arrays precede
    # monSpeedValues, ioQueue, ioBuffer and the battle script buffer.
    stages = 0x2D58
    speed = stages - 0x18 - 4 - (4 * 4 + 4 * 4 * 16 + 4 * 256 + 400 * 4)
    action = speed - 4
    assert (action, speed) == (0x21E8, 0x21EC)
    for address in (action, speed, stages, stages - 0x18 + 0x68):
        # Require repeated references. This corroborates the layout only,
        # not the current battle or the order values during a switch.
        if data.count(pack("<I", address)) < 2:
            raise AssertionError(f"{game!r} overlay {overlay}: missing {address:#x}")
    # Follow Me targeting reads the side word at context + 0x1c4
    # (field + 0x44), tests bit 20 and extracts bits 21-22. JP DP
    # emits an explicit CMP before BEQ, other builds use the shift flags.
    marker = rb"\x08\x58\xc1\x02\xc9\x0f(?:\x00\x29)?.\xd0\x40\x02[\x80-\x82]\x0f"
    for match in re.finditer(marker, data, re.S):
        at = match.start() - 6
        if data[at+1] in (0x48, 0x49):  # LDR literal
            address = ((at + 4) & ~3) + 4 * data[at]
            base = unpack_from("<I", data, address)[0]
        elif data[at:at+2] == bytes.fromhex("8000"):  # LSLS r0, r0, #2
            if bytes.fromhex("7120") not in data[at-32:at]:
                continue
            base = 0x71 << 2
        else:
            continue
        if base == 0x180 + 0x44:
            break
    else:
        raise AssertionError(f"{game!r} overlay {overlay}: Follow Me side word")
    return 1


if __name__ == "__main__":
    paths = [Path(x) for x in sys.argv[1:]] or Path("roms").rglob("*.nds")
    count = sum(verify(path) for path in paths)
    if not count:
        raise SystemExit("No supported local Gen IV ROMs found")
    print("Verified Gen IV battle order layout references:", count)
