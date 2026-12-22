"""Offline field layout check. Uses local ROMs only and never writes game data."""
from pathlib import Path
import struct
import sys

import ndspy.rom


def verify(path, profiles):
    with path.open("rb") as f:
        code = f.read(16)[12:16].decode("ascii", errors="replace")
    if code not in profiles or code[:3] not in ("IRB", "IRA", "IRE", "IRD"):
        return 0
    bw = code[2] in "BA"
    key = 93 if bw else 167
    overlay = ndspy.rom.NintendoDSRom.fromFile(str(path)).loadArm9Overlays([key])[key]
    data = overlay.data
    # IsIllusionEnabled and TransformCheck read bits 6 and 5 at +0x1b.
    assert bytes.fromhex("c07e4006c00f7047") in data, code
    assert bytes.fromhex("c07e8006c00f7047") in data, code
    # SWAN IRDO 021D5B3C. The countdown skips 255 and clears weather at zero.
    tick = bytes.fromhex("0268002a0bd04168ff2908d0491e416005d111060a0e00210160101c70470020")
    assert data.count(tick) == 1, code
    wrapper = data.index(tick) - 0x88
    assert data[wrapper:wrapper+8] == bytes.fromhex("011c0148014b1847"), code
    field, getter = struct.unpack_from("<II", data, wrapper+8)
    offset = getter - 1 - overlay.ramAddress
    # The field flag table is indexed by four-byte words at field + 0x148.
    assert data[offset:offset+12] == bytes.fromhex("890041185220800008587047"), code
    delta = profiles[code] - field
    if code[3] not in "JDFIOS":
        print(code, "unverified region, observed delta", hex(delta))
        return 0
    expected = (0x3E600 if bw else 0x40AE4) if code[3] == "J" else (0x3E5C0 if bw else 0x40B04)
    assert delta == expected, (code, hex(delta))
    return 1


if __name__ == "__main__":
    lines = Path("assets/ironmon/nds.txt").read_text().splitlines()
    profiles = {s.split()[0]: int(s.split()[2]) for s in lines if s.startswith("IR")}
    files = [Path(s) for s in sys.argv[1:]] or Path("roms").rglob("*.nds")
    count = sum(verify(path, profiles) for path in files)
    if not count:
        raise SystemExit("No supported local Gen V ROMs found")
    print("Verified Gen V field and weather layouts:", count)
