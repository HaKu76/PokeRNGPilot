"""Compare Gen IV and Black/White roamer maps in PartyReader with local ROMs.

Run python tests/tracker_roamer_maps.py [directory or .nds files] with ndspy.
Defaults to roms/. Reads ARM9 or overlay 10, never saves or live RAM.
"""
from pathlib import Path
import re
from struct import calcsize, pack, unpack_from
import sys

from ndspy.code import loadOverlayTable
from ndspy.codeCompression import decompress


ROOT = Path(__file__).resolve().parents[1]


def tracker_maps():
    source = (ROOT / "src/PartyReader.cs").read_text(encoding="utf-8")
    tables = {}
    for region, count in (("Sinnoh", 29), ("Johto", 16), ("Kanto", 25), ("Unova", 16)):
        field = region + "RoamerMaps"
        match = re.search(rf"\b{field}\s*=\s*\{{([^}}]+)\}}\s*;", source)
        if not match:
            raise AssertionError(f"PartyReader: missing {field}")
        body = re.sub(r"//[^\n]*|/\*.*?\*/", "", match[1], flags=re.S)
        values = tuple(int(v, 0) for v in body.split(",") if v.strip())
        if len(values) != count or len(set(values)) != count:
            raise AssertionError(f"{field}: expected {count} distinct maps, got {values}")
        tables[region] = values
    return tables


def read_code(rom, header, bw):
    length = Path(rom.name).stat().st_size

    def section(offset, size):
        if size <= 0 or offset + size > length:
            raise AssertionError(f"{rom.name}: invalid section at {offset:#x}")
        rom.seek(offset)
        return rom.read(size)

    if not bw:
        offset, _, base, size = unpack_from("<4I", header, 0x20)
        return base, decompress(section(offset, size))

    fat, fat_size, overlay, size = unpack_from("<4I", header, 0x48)

    def read_file(_, file_id):
        if (file_id + 1) * 8 > fat_size:
            raise AssertionError(f"{rom.name}: invalid overlay file ID {file_id}")
        start, end = unpack_from("<2I", section(fat + 8 * file_id, 8))
        return section(start, end - start)

    code = loadOverlayTable(section(overlay, size), read_file, [10])[10]
    return code.ramAddress, code.data


def verify(path, tables):
    with path.open("rb") as rom:
        header = rom.read(0x58)
        bw = header[12:15] in (b"IRB", b"IRA")
        if not bw and header[12:15] not in (b"ADA", b"APA", b"CPU", b"IPK", b"IPG"):
            return False
        if len(header) != 0x58:
            raise AssertionError(f"{path.name}: truncated NDS header")
        code = header[12:16].decode("ascii")
        base, data = read_code(rom, header, bw)

    # Locate the start independently of the C# lists and ROM language.
    # pokediamond UNK_020F7460 ends with Valley Windworks and Fuego Ironworks.
    # HGSS stores the Johto and Kanto maps consecutively in a single table.
    # BW uses u16s, two references in overlay 10 and a 0xffff terminator.
    if bw:
        regions = ("Unova",)
        signature = pack("<6H", 319, 321, 326, 329, 331, 337)
    else:
        hgss = code.startswith("IP")
        regions = ("Johto", "Kanto") if hgss else ("Sinnoh",)
        first = 33 if hgss else 342
        signature = pack("<6I", *range(first, first + 6))
    item = "H" if bw else "I"
    pos = data.find(signature)
    if data.count(signature) != 1 or pos % calcsize("<" + item):
        raise AssertionError(f"{path.name}: expected one aligned roamer table")
    if data.count(pack("<I", base + pos)) < (2 if bw else 1):
        raise AssertionError(f"{path.name}: expected one referenced roamer table")
    print(f"{code} rev {header[30]} {'overlay 10' if bw else 'ARM9'} {base + pos:08X}")
    for region in regions:
        expected = tables[region]
        fmt = f"<{len(expected)}{item}"
        actual = unpack_from(fmt, data, pos)
        for index, (stored, read) in enumerate(zip(expected, actual)):
            if stored != read:
                raise AssertionError(
                    f"{path.name} {region}RoamerMaps[{index}]: PartyReader {stored}, ROM {read}"
                )
        pos += calcsize(fmt)
    if bw and unpack_from("<H", data, pos)[0] != 0xFFFF:
        raise AssertionError(f"{path.name}: missing Unova roamer table terminator")
    return True


if __name__ == "__main__":
    tables = tracker_maps()
    paths = [Path(arg) for arg in sys.argv[1:]] or [ROOT / "roms"]
    files = set()
    for path in paths:
        if path.is_dir():
            files.update(path.rglob("*.nds"))
        elif path.is_file() and path.suffix.lower() == ".nds":
            files.add(path)
        else:
            raise SystemExit(f"Expected a ROM directory or .nds file: {path}")
    checked = sum(verify(path, tables) for path in sorted(files) if path.is_file())
    if not checked:
        raise SystemExit("No supported local Gen IV or Black/White ROMs found")
    print("Roamer maps verified against ROMs:", checked)
