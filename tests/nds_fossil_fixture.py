"""Change only the pending fossil and general block CRC on an isolated museum copy."""
import binascii
import hashlib
from pathlib import Path
import struct
import sys


def stage(source, target, dex):
    lab = Path(__file__).resolve().parents[1] / "build" / "nds-lab"
    if (target.resolve().parent.parent != lab or target.name != "lake.sav"
            or not target.parent.name.startswith(f"story-{dex}-")
            or dex not in (138, 140, 142, 345, 347, 410) or target.stat().st_nlink != 1):
        raise ValueError("Expected a private museum copy")
    raw = source.read_bytes()
    if "-CPU" in target.parent.name:
        expected = "d334152a6c53bc83ffe6195e80a92271d22a44af491da014915f5d4e800ae073"
        block, pending, size, checksum = 0x40000, 0xf14, 0xcf18, 0xcf2a
    else:
        expected = "3aadb364679eb2975c156a22836fa2fb39175861292eabedf4d60c89b5bd445a"
        block, pending, size, checksum = 0, 0xf04, 0xc0ec, 0xc0fe
    if hashlib.sha256(raw).hexdigest() != expected:
        raise ValueError("Not the museum save")
    data = bytearray(raw)
    struct.pack_into("<H", data, block + pending, dex)
    struct.pack_into("<H", data, block + checksum, binascii.crc_hqx(data[block:block + size], 0xffff))
    if target.read_bytes() == raw:
        target.write_bytes(data)
    elif target.read_bytes() != data:
        raise ValueError("Unexpected changes to the lab save")
    return hashlib.sha256(data).hexdigest()


if __name__ == "__main__":
    print(stage(Path(sys.argv[1]), Path(sys.argv[2]), int(sys.argv[3])))
