"""Read-only Gen IV BattleContext layout checks on local ROM overlays."""
from pathlib import Path
from struct import pack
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
    return 1


if __name__ == "__main__":
    paths = [Path(x) for x in sys.argv[1:]] or Path("roms").rglob("*.nds")
    count = sum(verify(path) for path in paths)
    if not count:
        raise SystemExit("No supported local Gen IV ROMs found")
    print("Verified Gen IV battle order layout references:", count)
