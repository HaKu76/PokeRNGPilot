"""Verify Shadow move tables against local GameCube discs, or rebuild with --write.

English names come from common_rel. The separate US message bank in the
executable contains descriptions. Japanese images need no translation and
are used to compare the complete numeric records with the English discs.
"""
import argparse
from pathlib import Path
from struct import iter_unpack, unpack_from
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.append(str(ROOT / "tests"))
from tracker_evolutions_gc import common_rel
from tracker_gc_opponent import Dol
from tracker_gc_battle import symbols, u32


# common_rel move symbol, count including the end marker, US message banks.
TABLES = {"GC6": (62, 358, 0x59890, 0x2CC810),
          "GXX": (124, 375, 0x4E274, 0x374FC0)}


def message_reader(data, base):
    count, language = unpack_from(">H2s", data, base+4)
    assert language == b"US"
    offsets = dict(iter_unpack(">II", data[base+16:base+16+count*8]))

    def read(key):
        pos = base + offsets[key]
        result = []
        while True:
            char, = unpack_from(">H", data, pos)
            pos += 2
            if char == 0:
                return " ".join("".join(result).split())
            if char == 0xFFFF:
                assert data[pos] == 0  # newline is a three-byte command
                pos += 1
                result.append(" ")
            else:
                result.append(chr(char))
    return read


def rows(game, block, name, note):
    xd = game == "GXX"
    for i in range(len(block) // 56):
        move = block[i*56:i*56+56]
        key = 356 + i
        assert unpack_from(">H", move, 30 if xd else 28)[0] == key
        title = name(u32(move, 32))
        if key == TABLES[game][1] - 1:
            assert title == "????"  # sealed move slot, not an attack
            continue
        assert title.startswith("SHADOW ")
        power, = unpack_from(">H", move, 24 if xd else 22)
        # The last six status moves before Shadow Half also carry a 2 at
        # +19. Only regular damage (1) and fixed damage (10) use that split.
        assert move[52] in (1, 3, 5, 6, 10)
        category = move[19] if move[52] in (1, 10) else 0
        assert category in (0, 1, 2)
        yield key, title.title(), power, move[1], move[4], category, note(u32(move, 44))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("images", type=Path, nargs="*")
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    blocks, output = {}, {}
    for path in args.images or (ROOT / "roms").rglob("*.iso"):
        with path.open("rb") as stream:
            code = stream.read(4).decode("ascii", "replace")
            game = code[:3]
            if game not in TABLES or code[3:] not in ("J", "E"):
                continue
            index, count, names, notes = TABLES[game]
            rel = common_rel(stream)
            offsets = list(symbols(rel))
            start = offsets[index][1]
            assert u32(rel, offsets[index+1][1]) == count
            block = rel[start + 356*56:start + count*56]
            assert blocks.setdefault(game, block) == block, code
            if code[3:] == "E":
                output[game] = list(rows(game, block, message_reader(rel, names),
                                         message_reader(Dol(stream).data, notes)))
            print(code, count - 357, "Shadow move records")
    if not output:
        raise SystemExit("Supply a US disc to check the English text")
    for game, data in output.items():
        path = ROOT / "assets" / "ironmon" / f"shadow{game}.txt"
        text = "".join("\t".join(map(str, row)) + "\n" for row in data)
        if args.write:
            path.write_bytes(text.encode("utf8"))
        assert path.read_text(encoding="utf8") == text, path
        print(path.name, len(data), "verified")


if __name__ == "__main__":
    main()
