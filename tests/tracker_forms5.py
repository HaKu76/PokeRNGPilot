"""Check the two Gen V ChangeForm writes using local ARM9 and battle overlays."""
from pathlib import Path
import struct
import sys

from ndspy.codeCompression import decompress


def verify(path):
    with path.open("rb") as rom:
        header = rom.read(0x60)
        game = header[12:16].decode("ascii", errors="replace")
        if game[:3] not in ("IRA", "IRB", "IRD", "IRE"):
            return None
        overlay = 93 if game[2] in "AB" else 167
        fat, _, table, size = struct.unpack_from("<4I", header, 0x48)
        rom.seek(table)
        entries = struct.iter_unpack("<8I", rom.read(size))
        entry, = (row for row in entries if row[0] == overlay)
        _, base, _, _, _, _, file_id, flags = entry
        rom.seek(fat + 8 * file_id)
        start, end = struct.unpack("<II", rom.read(8))
        rom.seek(start)
        data = rom.read(end - start)
        if flags & 0x1000000:
            data = decompress(data)
        start, _, arm_base, size = struct.unpack_from("<4I", header, 0x20)
        rom.seek(start)
        arm = decompress(rom.read(size))

    # ChangeForm(BattleMon *r0, form r1): r7 = 0x141, strb r4,[r5,r7].
    # IRDO.yml resolves the BL at +0x16 to PokeParty_ChangeForme([r5], r4).
    head = bytes.fromhex("f8b5144f051c0c1cec552868")
    assert data.count(head) == 1, game
    pos = data.index(head)
    assert pos % 4 == 0 and struct.unpack_from("<I", data, pos + 0x54)[0] == 0x141, game
    assert data[pos+16:pos+22] == bytes.fromhex("061c2868211c"), game
    hi, lo = struct.unpack_from("<HH", data, pos + 22)
    assert hi & 0xfc00 == 0xf400 and lo & 0xf800 == 0xf800, game
    change = base + pos + 26 + ((hi & 0x7ff) - 2048) * 4096 + (lo & 2047) * 2
    if game == "IRDO":
        assert (base + pos, change) == (0x21bbf18, 0x201c890)
    offset = change - arm_base
    assert 0 <= offset < len(arm) - 32, game
    assert arm[offset:offset+30] == bytes.fromhex(
        "70b5051c0e1c00f0cff90006040e281c311c00f00df8061c012e02d1281c"
    ), game
    return game


if __name__ == "__main__":
    folder = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("roms")
    games = {verify(path) for path in folder.glob("*.nds")} - {None}
    assert games, "No Gen V ROMs found"
    print("Gen V ChangeForm:", len(games), *sorted(games))
