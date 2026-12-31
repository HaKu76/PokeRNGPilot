"""Set the visible name in a private Gen 4 test battery only."""
import binascii
import hashlib
from pathlib import Path
import struct
import sys


def bw_haku(battery):
    """Normalize only the two trainer blocks of the verified early BW fixture."""
    data = bytearray(battery)
    if len(data) != 0x80000:
        raise ValueError("Unexpected BW battery size")
    for base in (0, 0x24000):
        trainer, table = base + 0x19400, base + 0x23f00
        def crc(start, length):
            return binascii.crc_hqx(data[start:start+length], 0xffff).to_bytes(2, "little")
        old = crc(trainer, 0x68)
        if (data[trainer+0x6a:trainer+0x6c] != old or data[table+54:table+56] != old
                or data[table+0x9a:table+0x9c] != crc(table, 0x8c)):
            raise ValueError("Invalid BW trainer or checksum table")
        data[trainer+4:trainer+20] = struct.pack("<8H", *map(ord, "ＨＡＫＵ"), 0xffff, 0, 0, 0)
        data[trainer+0x6a:trainer+0x6c] = data[table+54:table+56] = crc(trainer, 0x68)
        data[table+0x9a:table+0x9c] = crc(table, 0x8c)
    return bytes(data)


def stage(path, expected):
    lab = Path(__file__).resolve().parents[1] / "build" / "nds-lab"
    if (path.resolve().parent.parent != lab or path.name != "lake.sav"
            or not path.parent.name.startswith(("story-", "panel-", "route-", "door-")) or path.stat().st_nlink != 1):
        raise ValueError("Expected an isolated lab battery")
    data = bytearray(path.read_bytes())
    if len(data) != 0x80000 or hashlib.sha256(data).hexdigest() != expected.lower():
        raise ValueError("Unexpected lab battery")
    code = path.parent.name.split("-")[-2]
    offset, size, crc = ((0x68, 0xcf18, 0xcf2a) if code.startswith("CPU") else
                         (0x64, 0xf618, 0xf626) if code.startswith("IP") else
                         (0x64, 0xc0ec, 0xc0fe))
    valid = 0
    for block in (0, 0x40000):
        if binascii.crc_hqx(data[block:block+size], 0xffff) != struct.unpack_from("<H", data, block+crc)[0]:
            continue
        valid += 1
        struct.pack_into("<8H", data, block+offset, 0xb3, 0xac, 0xb6, 0xc0, 0xffff, 0, 0, 0)
        struct.pack_into("<H", data, block+crc, binascii.crc_hqx(data[block:block+size], 0xffff))
    if not valid:
        raise ValueError("Invalid general block")
    path.write_bytes(data)
    print(hashlib.sha256(data).hexdigest())


if __name__ == "__main__":
    stage(Path(sys.argv[1]), sys.argv[2])
